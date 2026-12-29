using FluentAssertions;
using Google.Protobuf;
using Leaderboard.Contracts.Collection.V1;
using Moq;
using Player.Application.Features.GameSessionUseCase;
using Player.Application.Features.GameSessionUseCase.ChangeSessionHero;
using Player.Application.Features.GameSessionUseCase.JoinLobby;
using Player.Application.Features.GameSessionUseCase.KickMember;
using Player.Application.Features.GameSessionUseCase.LeaveLobby;
using Player.Application.Features.GameSessionUseCase.LeaveRun;
using Player.Application.Features.GameSessionUseCase.SetReady;
using Player.Application.Features.GameSessionUseCase.StartSession;
using Player.Application.Features.GameSessionUseCase.TransferOwnership;
using Player.Application.Ports;
using Player.Application.Statistics;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Test.Features.GameSessionUseCase;

public sealed class LobbyCommandsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly Mock<IGameSessionRepository> _repository = new();
    private readonly List<OutboxMessage> _outbox = [];
    private readonly IClock _clock = Mock.Of<IClock>(clock => clock.UtcNow == Now);
    private readonly Guid _ownerId = Guid.NewGuid();
    private readonly Guid _secondId = Guid.NewGuid();
    private readonly Guid _thirdId = Guid.NewGuid();
    private readonly GameSession _lobby;

    public LobbyCommandsTests()
    {
        _lobby = new GameSession
        {
            Id = Guid.NewGuid(),
            CreatorPlayerId = _ownerId,
            OwnerPlayerId = _ownerId,
            InviteCode = "K7M2QX",
            Status = GameSessionStatus.Lobby,
            Mode = "Solo",
            Members = [Member(_ownerId, seniority: 0), Member(_secondId, seniority: 1)],
        };
        _repository
            .Setup(x => x.GetIdempotencyKeyAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IdempotencyKey?)null);
        _repository
            .Setup(x => x.GetByIdForUpdateAsync(_lobby.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_lobby);
        _repository
            .Setup(x => x.GetByInviteCodeForUpdateAsync("K7M2QX", It.IsAny<CancellationToken>()))
            .ReturnsAsync(_lobby);
        _repository
            .Setup(x =>
                x.FindOpenSessionIdForHeroAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((Guid?)null);
        _repository
            .Setup(x => x.AddOutboxMessage(It.IsAny<OutboxMessage>()))
            .Callback<OutboxMessage>(_outbox.Add);
    }

    // ---- leaving a run

    [Fact]
    public async Task LeaveRun_AMember_LeavesTheRunThatGoesOn()
    {
        Guid runId = StartRun();
        Mock<IDungeonRunAbandoner> dungeon = new();
        _lobby.LastActiveAt = Now;
        var effective = Now.AddSeconds(-5);
        dungeon
            .Setup(x => x.LeaveRunAsync(_lobby.Id, runId, _secondId, _token))
            .ReturnsAsync(new DungeonDeparture(true, effective));

        GameSessionSnapshot result = await LeaveRun(dungeon, _secondId);

        result.Members.Select(member => member.PlayerId).Should().Equal(_ownerId);
        result.State.Should().Be("Active");
        await LeaveRun(dungeon, _secondId);
        dungeon.Verify(x => x.LeaveRunAsync(_lobby.Id, runId, _secondId, _token), Times.Once);
        var envelope = GameEventEnvelope.Parser.ParseFrom(_outbox.Single().Body);
        envelope.EventType.Should().Be("player.game-session-participant-left");
        var fields = envelope.ParticipantLeft;
        fields.Phase.Should().Be("run");
        fields.RunId.Should().Be(runId.ToString("D"));
        fields.TransitionSeq.Should().Be(1);
        envelope.OccurredAt.ToDateTimeOffset().Should().Be(effective);
        _lobby.LastActiveAt.Should().Be(Now);
        _lobby.Members.Single(m => m.Hero.PlayerId == _secondId).LeftAt.Should().Be(effective);
    }

    [Fact]
    public async Task LeaveRun_TheOwner_IsRefused()
    {
        StartRun();

        await FluentActions
            .Awaiting(() => LeaveRun(new Mock<IDungeonRunAbandoner>(), _ownerId))
            .Should()
            .ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task LeaveRun_WhenTheRunHasEnded_KeepsTheMember()
    {
        StartRun();

        await FluentActions
            .Awaiting(() => LeaveRun(new Mock<IDungeonRunAbandoner>(), _secondId))
            .Should()
            .ThrowAsync<ConflictException>();
        _lobby.Members.Should().OnlyContain(member => member.IsPresent);
        _outbox.Should().BeEmpty();
        _lobby.TransitionSequence.Should().Be(0);
    }

    private Guid StartRun()
    {
        _lobby.Status = GameSessionStatus.Active;
        _lobby.DungeonRunId = Guid.NewGuid();
        return _lobby.DungeonRunId.Value;
    }

    private Task<GameSessionSnapshot> LeaveRun(Mock<IDungeonRunAbandoner> dungeon, Guid playerId) =>
        new LeaveRunCommandHandler(_repository.Object, dungeon.Object, _clock).Handle(
            new LeaveRunCommand(playerId, _lobby.Id),
            _token
        );

    // ---- join

    [Fact]
    public async Task Join_WithTheCode_AddsTheHeroAndAnnouncesIt()
    {
        Hero hero = HeroOf(_thirdId);
        Guid commandId = Guid.NewGuid();

        GameSessionSnapshot result = await Join(hero, " k7m2qx ", commandId);

        result.Members.Select(member => member.PlayerId).Should().Contain(_thirdId);
        result.Members.Should().HaveCount(3);
        result.InviteCode.Should().Be("K7M2QX");
        _repository.Verify(
            x => x.AddMember(It.Is<GameSessionMember>(m => m.HeroId == hero.Id)),
            Times.Once
        );
        GameEventEnvelope envelope = GameEventEnvelope.Parser.ParseFrom(_outbox.Single().Body);
        GameEventContract.Validate(envelope).Should().BeEmpty();
        envelope.EventType.Should().Be("player.game-session-participant-joined");
        envelope.ParticipantJoined.IsCreator.Should().BeFalse();
        envelope.ParticipantJoined.Actor.PlayerId.Should().Be(_thirdId.ToString("D"));
        envelope.CausationId.Should().Be(commandId.ToString("D"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("SHORT")]
    [InlineData("K7M2QO")] // O is not in the alphabet
    [InlineData("AAAAAA")] // well formed, unknown
    public async Task Join_UnknownCode_IsNotFound(string code)
    {
        _repository
            .Setup(x => x.GetByInviteCodeForUpdateAsync("AAAAAA", It.IsAny<CancellationToken>()))
            .ReturnsAsync((GameSession?)null);

        var act = () => Join(HeroOf(_thirdId), code);

        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Theory]
    [InlineData(GameSessionStatus.Active)]
    [InlineData(GameSessionStatus.Abandoned)]
    public async Task Join_LobbyNoLongerOpen_LooksLikeAnUnknownCode(GameSessionStatus status)
    {
        _lobby.Status = status;

        var act = () => Join(HeroOf(_thirdId), "K7M2QX");

        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task Join_FifthHero_IsRefusedAsFull()
    {
        _lobby.Members.Add(Member(Guid.NewGuid(), 2));
        _lobby.Members.Add(Member(Guid.NewGuid(), 3));

        var act = () => Join(HeroOf(_thirdId), "K7M2QX");

        (await act.Should().ThrowAsync<ConflictException>()).WithMessage("*full*");
        _repository.Verify(x => x.AddMember(It.IsAny<GameSessionMember>()), Times.Never);
        _outbox.Should().BeEmpty();
    }

    [Fact]
    public async Task Join_FourthHero_Fits()
    {
        _lobby.Members.Add(Member(Guid.NewGuid(), 2));

        GameSessionSnapshot result = await Join(HeroOf(_thirdId), "K7M2QX");

        result.Members.Should().HaveCount(4);
    }

    [Fact]
    public async Task Join_ALeftMemberDoesNotCountTowardsTheLimit()
    {
        _lobby.Members.Add(Member(Guid.NewGuid(), 2));
        _lobby.Members.Add(Member(Guid.NewGuid(), 3));
        GameSessionMember gone = _lobby.Members.Last();
        gone.MemberStatus = GameSessionMemberStatus.Left;
        gone.LeftAt = Now;

        GameSessionSnapshot result = await Join(HeroOf(_thirdId), "K7M2QX");

        result.Members.Should().HaveCount(4);
    }

    [Fact]
    public async Task Join_HeroLookingForAMatch_IsRefused()
    {
        Hero hero = HeroOf(_thirdId);
        _repository
            .Setup(x => x.IsHeroSearchingAsync(hero.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var act = () => Join(hero, "K7M2QX");

        (await act.Should().ThrowAsync<ConflictException>()).WithMessage("*looking for a match*");
        _repository.Verify(x => x.AddMember(It.IsAny<GameSessionMember>()), Times.Never);
    }

    [Fact]
    public async Task Join_AlreadyInTheLobby_IsRefused()
    {
        var act = () => Join(HeroOf(_secondId), "K7M2QX");

        (await act.Should().ThrowAsync<ConflictException>()).WithMessage("*already in this lobby*");
    }

    [Fact]
    public async Task Join_HeroBusyElsewhere_IsRefusedWithTheOtherSession()
    {
        Hero hero = HeroOf(_thirdId);
        Guid other = Guid.NewGuid();
        _repository
            .Setup(x => x.FindOpenSessionIdForHeroAsync(hero.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(other);

        var act = () => Join(hero, "K7M2QX");

        (await act.Should().ThrowAsync<HeroAlreadyInSessionException>())
            .Which.ActiveSessionId.Should()
            .Be(other);
    }

    [Fact]
    public async Task Join_HeroTooFarInDungeonLevel_IsRefused()
    {
        Hero hero = HeroOf(_thirdId);
        hero.DungeonLevel = 4; // the lobby holds level 1 heroes

        var act = () => Join(hero, "K7M2QX");

        (await act.Should().ThrowAsync<ConflictException>()).WithMessage("*within two levels*");
    }

    [Fact]
    public async Task Join_AHeroThatLeftBefore_ComesBackOnItsRowNotAsADuplicate()
    {
        GameSessionMember gone = _lobby.Members.Last();
        gone.JoinedAt = Now.AddMinutes(-10);
        gone.MemberStatus = GameSessionMemberStatus.Left;
        gone.LeftAt = Now.AddMinutes(-5);
        gone.IsReady = true;
        _lobby.Members.Add(Member(_thirdId, seniority: -1));

        GameSessionSnapshot result = await Join(gone.Hero, "K7M2QX");

        result
            .Members.Select(member => member.PlayerId)
            .Should()
            .Equal(_ownerId, _thirdId, _secondId);
        gone.IsPresent.Should().BeTrue();
        gone.IsReady.Should().BeFalse();
        _repository.Verify(x => x.AddMember(It.IsAny<GameSessionMember>()), Times.Never);
    }

    [Fact]
    public async Task Join_ReturningWithTheSameHero_EmitsTwoDistinctEntryFacts()
    {
        var hero = HeroOf(_thirdId);
        await Join(hero, "K7M2QX");
        await Leave(_thirdId);
        await Join(hero, "K7M2QX");

        var entries = _outbox
            .Where(m => m.RoutingKey == "player.game-session-participant-joined.v1")
            .Select(m => GameEventEnvelope.Parser.ParseFrom(m.Body))
            .ToList();
        entries.Should().HaveCount(2);
        var joins = entries.Select(e => e.ParticipantJoined).ToList();
        joins.Select(item => item.TransitionSeq).Should().Equal(1UL, 3UL);
        joins.Should().OnlyContain(item => item.Origin == "manual");
        var left = GameEventEnvelope.Parser.ParseFrom(_outbox[1].Body).ParticipantLeft;
        var departure = left;
        departure.Phase.Should().Be("lobby");
        departure.HasRunId.Should().BeFalse();
        departure.TransitionSeq.Should().Be(2);
        entries.Select(e => e.MessageId).Should().OnlyHaveUniqueItems();
        entries.Select(e => e.TransactionId).Should().OnlyHaveUniqueItems();
        foreach (var entry in entries)
        {
            GameEventContract.Validate(entry).Should().BeEmpty();
            entry.OccurredAt.ToDateTimeOffset().Should().Be(Now);
            entry.ParticipantJoined.GameSessionId.Should().Be(_lobby.Id.ToString("D"));
            entry.ParticipantJoined.Actor.PlayerId.Should().Be(_thirdId.ToString("D"));
            entry.ParticipantJoined.Actor.HeroId.Should().Be(hero.Id.ToString("D"));
            entry.ParticipantJoined.IsCreator.Should().BeFalse();
        }
    }

    [Fact]
    public async Task Join_ReplayedCommand_ReturnsTheSameLobbyAndAddsNothing()
    {
        Hero hero = HeroOf(_thirdId);
        Guid commandId = Guid.NewGuid();
        GameSessionSnapshot first = await Join(hero, "K7M2QX", commandId);
        _repository
            .Setup(x => x.GetIdempotencyKeyAsync(commandId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new IdempotencyKey
                {
                    Key = commandId,
                    PlayerId = _thirdId,
                    Scope = "game-session.join-lobby",
                    RequestFingerprint = LobbyFingerprint("K7M2QX", hero.Id),
                    ProducedResourceId = _lobby.Id,
                }
            );
        _repository
            .Setup(x => x.GetByIdAsync(_lobby.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_lobby);

        GameSessionSnapshot replay = await Join(hero, "K7M2QX", commandId);

        replay.SessionId.Should().Be(first.SessionId);
        replay.AlreadyExists.Should().BeTrue();
        _repository.Verify(x => x.AddMember(It.IsAny<GameSessionMember>()), Times.Once);
        _outbox.Should().ContainSingle();
    }

    // ---- leave

    [Fact]
    public async Task Leave_Member_LeavesAndTheLeaderboardHearsIt()
    {
        GameSessionSnapshot result = await Leave(_secondId);

        result.Members.Select(member => member.PlayerId).Should().Equal(_ownerId);
        result.OwnerPlayerId.Should().Be(_ownerId);
        GameEventEnvelope envelope = GameEventEnvelope.Parser.ParseFrom(_outbox.Single().Body);
        GameEventContract.Validate(envelope).Should().BeEmpty();
        envelope.EventType.Should().Be("player.game-session-participant-left");
        envelope.ParticipantLeft.Reason.Should().Be(ParticipantLeaveReason.Voluntary);
        envelope.ParticipantLeft.Actor.PlayerId.Should().Be(_secondId.ToString("D"));
    }

    [Fact]
    public async Task Leave_Owner_GivesTheLobbyToTheMemberHereTheLongest()
    {
        _lobby.Members.Add(Member(_thirdId, seniority: 2));

        GameSessionSnapshot result = await Leave(_ownerId);

        result.OwnerPlayerId.Should().Be(_secondId);
        result.Members.Single(member => member.IsOwner).PlayerId.Should().Be(_secondId);
        result.Members.Select(member => member.PlayerId).Should().Equal(_secondId, _thirdId);
        result.State.Should().Be("Lobby");
        _lobby.CreatorPlayerId.Should().Be(_ownerId, "the creator is history, never rewritten");
    }

    [Fact]
    public async Task Leave_LastMember_ClosesTheLobby()
    {
        _lobby.Members.Remove(_lobby.Members.Last());

        GameSessionSnapshot result = await Leave(_ownerId);

        result.State.Should().Be("Abandoned");
        result.FailureReason.Should().Be("LobbyEmpty");
        _outbox.Should().HaveCount(2);
        var close = ContextEvents.Read(_outbox.Last(), "P08", _lobby.Id);
        close.GetProperty("game_session_id").GetGuid().Should().Be(_lobby.Id);
        close.GetProperty("outcome").GetString().Should().Be("cancelled");
        close.GetProperty("closed_at").GetDateTimeOffset().Should().Be(Now);
        close.GetProperty("participants").GetArrayLength().Should().Be(0);
        close.GetProperty("transition_seq").GetInt64().Should().Be(_lobby.TransitionSequence);
        close.TryGetProperty("run_id", out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("LobbyExpired", "expired")]
    [InlineData("HeroDeleted", "cancelled")]
    public void TerminalLobbyDecision_SnapshotsMembersBeforeReleaseAndCannotBeRepeated(
        string reason,
        string outcome
    )
    {
        void Close() =>
            GameSessionTermination.Close(
                _repository.Object,
                _lobby,
                GameSessionStatus.Abandoned,
                reason,
                "system",
                Now
            );
        Close();
        Close();
        var decision = ContextEvents.Read(_outbox.Single(), "P08", _lobby.Id);
        decision.GetProperty("outcome").GetString().Should().Be(outcome);
        decision.GetProperty("participants").GetArrayLength().Should().Be(2);
        _lobby.Members.Should().OnlyContain(m => !m.IsPresent);
    }

    [Fact]
    public void MissingRunCannotCertifyAStart()
    {
        var transition = new GameSessionTransition { TargetStatus = GameSessionStatus.Active };
        Action action = () => StatisticsMessages.LobbyClosed(_lobby, transition);
        action.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task Leave_NotAMember_IsRefused()
    {
        var act = () => Leave(_thirdId);

        (await act.Should().ThrowAsync<ConflictException>()).WithMessage("*not in this lobby*");
        _outbox.Should().BeEmpty();
    }

    [Fact]
    public async Task Leave_AfterTheRunStarted_IsRefused()
    {
        _lobby.Status = GameSessionStatus.Active;

        var act = () => Leave(_secondId);

        (await act.Should().ThrowAsync<ConflictException>()).WithMessage("*locked*");
    }

    // ---- kick

    [Fact]
    public async Task Kick_ByTheOwner_RemovesTheMember()
    {
        GameSessionSnapshot result = await Kick(_ownerId, _secondId);

        result.Members.Select(member => member.PlayerId).Should().Equal(_ownerId);
        GameEventEnvelope
            .Parser.ParseFrom(_outbox.Single().Body)
            .ParticipantLeft.Reason.Should()
            .Be(ParticipantLeaveReason.Removed);
    }

    [Fact]
    public async Task Kick_ByAMember_IsRefused()
    {
        var act = () => Kick(_secondId, _ownerId);

        (await act.Should().ThrowAsync<ConflictException>()).WithMessage("*owner*");
        _outbox.Should().BeEmpty();
    }

    [Fact]
    public async Task Kick_Yourself_IsRefused()
    {
        var act = () => Kick(_ownerId, _ownerId);

        (await act.Should().ThrowAsync<ConflictException>()).WithMessage("*leave the lobby*");
    }

    [Fact]
    public async Task Kick_SomeoneNotThere_IsRefused()
    {
        var act = () => Kick(_ownerId, _thirdId);

        (await act.Should().ThrowAsync<ConflictException>()).WithMessage("*not in the lobby*");
    }

    // ---- ready

    [Fact]
    public async Task SetReady_FlipsOnlyTheCallers()
    {
        GameSessionSnapshot result = await Ready(_secondId, true);

        result.Members.Single(member => member.PlayerId == _secondId).IsReady.Should().BeTrue();
        result.Members.Single(member => member.PlayerId == _ownerId).IsReady.Should().BeFalse();
        (await Ready(_secondId, false))
            .Members.Single(member => member.PlayerId == _secondId)
            .IsReady.Should()
            .BeFalse();
    }

    [Fact]
    public async Task SetReady_NotAMember_IsRefused()
    {
        var act = () => Ready(_thirdId, true);

        await act.Should().ThrowAsync<ConflictException>();
    }

    // ---- transfer

    [Fact]
    public async Task Transfer_ToAMember_PassesTheCrownWithoutLeaving()
    {
        GameSessionSnapshot result = await Transfer(_ownerId, _secondId);

        result.OwnerPlayerId.Should().Be(_secondId);
        result.Members.Select(member => member.PlayerId).Should().Equal(_secondId, _ownerId);
        result.Members.Single(member => member.IsOwner).PlayerId.Should().Be(_secondId);
        _outbox.Should().BeEmpty("nobody joined or left");
    }

    [Fact]
    public async Task Transfer_ByAMember_IsRefused()
    {
        var act = () => Transfer(_secondId, _secondId);

        (await act.Should().ThrowAsync<ConflictException>()).WithMessage("*owner*");
    }

    [Fact]
    public async Task Transfer_ToSomeoneOutside_IsRefused()
    {
        var act = () => Transfer(_ownerId, _thirdId);

        (await act.Should().ThrowAsync<ConflictException>()).WithMessage("*must be in the lobby*");
        _lobby.OwnerPlayerId.Should().Be(_ownerId);
    }

    [Fact]
    public async Task Transfer_ToYourself_IsRefused()
    {
        var act = () => Transfer(_ownerId, _ownerId);

        await act.Should().ThrowAsync<ConflictException>();
    }

    // ---- start

    [Fact]
    public async Task Start_WhileAMemberIsNotReady_IsRefused()
    {
        var dungeon = new Mock<IDungeonClient>(MockBehavior.Strict);

        var act = () => Start(_ownerId, dungeon.Object);

        (await act.Should().ThrowAsync<ConflictException>()).WithMessage("*ready*");
        dungeon.VerifyNoOtherCalls();
        _outbox.Should().BeEmpty();
    }

    [Fact]
    public async Task Start_EveryoneReady_SendsTheWholeRosterAndNamesTheOwner()
    {
        _lobby.Members.Single(member => member.Hero.PlayerId == _secondId).IsReady = true;
        DungeonRunStart? sent = null;
        var dungeon = new Mock<IDungeonClient>();
        dungeon
            .Setup(x => x.StartRunAsync(It.IsAny<DungeonRunStart>(), It.IsAny<CancellationToken>()))
            .Callback<DungeonRunStart, CancellationToken>((start, _) => sent = start)
            .ReturnsAsync(new DungeonRun(Guid.NewGuid(), "seed"));

        GameSessionSnapshot result = await Start(_ownerId, dungeon.Object);

        result.State.Should().Be("Active");
        result.Mode.Should().Be("Party");
        sent!.Participants.Select(p => p.PlayerId).Should().BeEquivalentTo([_ownerId, _secondId]);
        sent.RequestedByPlayerId.Should().Be(_ownerId);
        sent.CreatorPlayerId.Should().Be(_ownerId);
        var close = ContextEvents.Read(_outbox.Single(), "P08", _lobby.Id);
        close.GetProperty("run_id").GetGuid().Should().Be(result.DungeonRunId!.Value);
        close.GetProperty("outcome").GetString().Should().Be("started");
        close
            .GetProperty("participants")
            .EnumerateArray()
            .Select(member =>
                (member.GetProperty("player_id").GetGuid(), member.GetProperty("hero_id").GetGuid())
            )
            .Should()
            .BeEquivalentTo(result.Members.Select(member => (member.PlayerId, member.Id)));
        GameSessionTermination.Close(
            _repository.Object,
            _lobby,
            GameSessionStatus.Completed,
            "Victory",
            "dungeon",
            Now.AddHours(1)
        );
        _outbox.Should().ContainSingle();
    }

    [Fact]
    public async Task Start_AfterTheOwnerChanged_TheNewOwnerStartsAndIsTheAuthority()
    {
        _lobby.OwnerPlayerId = _secondId;
        _lobby.Members.Single(member => member.Hero.PlayerId == _ownerId).IsReady = true;
        DungeonRunStart? sent = null;
        var dungeon = new Mock<IDungeonClient>();
        dungeon
            .Setup(x => x.StartRunAsync(It.IsAny<DungeonRunStart>(), It.IsAny<CancellationToken>()))
            .Callback<DungeonRunStart, CancellationToken>((start, _) => sent = start)
            .ReturnsAsync(new DungeonRun(Guid.NewGuid(), "seed"));

        await Start(_secondId, dungeon.Object);

        sent!.CreatorPlayerId.Should().Be(_secondId);
        (
            await ((Func<Task>)(() => Start(_ownerId, dungeon.Object)))
                .Should()
                .ThrowAsync<ConflictException>()
        ).WithMessage("*owner*");
    }

    // ---- change hero

    [Fact]
    public async Task ChangeHero_AMemberChangesItsOwnHeroAndStopsBeingReady()
    {
        GameSessionMember member = _lobby.Members.Single(m => m.Hero.PlayerId == _secondId);
        _lobby.Members.Add(Member(_thirdId, seniority: 2));
        member.IsReady = true;
        DateTimeOffset seniority = member.JoinedAt;
        Hero other = HeroOf(_secondId);
        _repository
            .Setup(x =>
                x.GetActiveHeroForUpdateAsync(other.Id, _secondId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(other);
        var handler = new ChangeSessionHeroCommandHandler(_repository.Object, _clock);

        GameSessionSnapshot result = await handler.Handle(
            new ChangeSessionHeroCommand(_secondId, _lobby.Id, other.Id, Guid.NewGuid()),
            _token
        );

        GameSessionMember replacement = _lobby.Members.Single(m => m.Hero.PlayerId == _secondId);
        replacement.HeroId.Should().Be(other.Id);
        replacement.IsReady.Should().BeFalse();
        replacement.JoinedAt.Should().Be(seniority);
        result
            .Members.Select(member => member.PlayerId)
            .Should()
            .Equal(_ownerId, _secondId, _thirdId);
        result.Members[1].Id.Should().Be(other.Id);
        var change = ContextEvents.Read(_outbox.Single(), "P15", _lobby.Id);
        change.GetProperty("game_session_id").GetGuid().Should().Be(_lobby.Id);
        change.GetProperty("previous_hero_id").GetGuid().Should().Be(member.HeroId);
        change.GetProperty("hero_id").GetGuid().Should().Be(other.Id);
        change.GetProperty("player_id").GetGuid().Should().Be(_secondId);
        change.GetProperty("changed_at").GetDateTimeOffset().Should().Be(Now);
        change.GetProperty("transition_seq").GetInt64().Should().Be(_lobby.TransitionSequence);

        await handler.Handle(
            new ChangeSessionHeroCommand(_secondId, _lobby.Id, other.Id, Guid.NewGuid()),
            _token
        );
        _outbox.Should().ContainSingle("selecting the same hero again is a no-op");
    }

    [Fact]
    public async Task ChangeHero_ByAStranger_IsRefused()
    {
        var handler = new ChangeSessionHeroCommandHandler(_repository.Object, _clock);

        var act = () =>
            handler.Handle(
                new ChangeSessionHeroCommand(_thirdId, _lobby.Id, Guid.NewGuid(), Guid.NewGuid()),
                _token
            );

        await act.Should().ThrowAsync<ConflictException>();
    }

    // ---- helpers

    private Task<GameSessionSnapshot> Join(Hero hero, string code, Guid? commandId = null)
    {
        _repository
            .Setup(x =>
                x.GetActiveHeroForUpdateAsync(hero.Id, hero.PlayerId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(hero);
        return new JoinLobbyCommandHandler(_repository.Object, _clock).Handle(
            new JoinLobbyCommand(hero.PlayerId, code, hero.Id, commandId ?? Guid.NewGuid()),
            _token
        );
    }

    private Task<GameSessionSnapshot> Leave(Guid playerId) =>
        new LeaveLobbyCommandHandler(_repository.Object, _clock).Handle(
            new LeaveLobbyCommand(playerId, _lobby.Id, Guid.NewGuid()),
            _token
        );

    private Task<GameSessionSnapshot> Kick(Guid playerId, Guid targetId) =>
        new KickMemberCommandHandler(_repository.Object, _clock).Handle(
            new KickMemberCommand(playerId, _lobby.Id, targetId, Guid.NewGuid()),
            _token
        );

    private Task<GameSessionSnapshot> Ready(Guid playerId, bool ready) =>
        new SetReadyCommandHandler(_repository.Object, _clock).Handle(
            new SetReadyCommand(playerId, _lobby.Id, ready, Guid.NewGuid()),
            _token
        );

    private Task<GameSessionSnapshot> Transfer(Guid playerId, Guid newOwnerId) =>
        new TransferOwnershipCommandHandler(_repository.Object, _clock).Handle(
            new TransferOwnershipCommand(playerId, _lobby.Id, newOwnerId, Guid.NewGuid()),
            _token
        );

    private Task<GameSessionSnapshot> Start(Guid playerId, IDungeonClient dungeon) =>
        new StartSessionCommandHandler(_repository.Object, dungeon, _clock).Handle(
            new StartSessionCommand(playerId, _lobby.Id, Guid.NewGuid()),
            _token
        );

    private static string LobbyFingerprint(string code, Guid heroId) =>
        Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes($"{code}:{heroId:N}")
            )
        );

    private static Hero HeroOf(Guid playerId) =>
        new()
        {
            Id = Guid.NewGuid(),
            PlayerId = playerId,
            Name = "Hero",
            ClassCode = "mage",
            Level = 1,
            DungeonLevel = 1,
        };

    private static GameSessionMember Member(Guid playerId, int seniority)
    {
        Hero hero = HeroOf(playerId);
        return new GameSessionMember
        {
            HeroId = hero.Id,
            Hero = hero,
            MemberStatus = GameSessionMemberStatus.Active,
            JoinedAt = Now.AddMinutes(seniority),
        };
    }
}
