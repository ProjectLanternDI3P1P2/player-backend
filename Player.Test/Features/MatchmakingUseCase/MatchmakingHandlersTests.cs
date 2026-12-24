using FluentAssertions;
using Google.Protobuf;
using Leaderboard.Contracts.Collection.V1;
using Moq;
using Player.Application.Features.MatchmakingUseCase;
using Player.Application.Features.MatchmakingUseCase.CancelMatchmaking;
using Player.Application.Features.MatchmakingUseCase.FormMatchmakingGroups;
using Player.Application.Features.MatchmakingUseCase.StartMatchmaking;
using Player.Application.Statistics;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Test.Features.MatchmakingUseCase;

public sealed class MatchmakingHandlersTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly Mock<IMatchmakingRepository> _queue = new();
    private readonly Mock<IGameSessionRepository> _sessions = new();
    private readonly IClock _clock = Mock.Of<IClock>(clock => clock.UtcNow == Now);
    private readonly List<MatchmakingQueueEntry> _added = [];
    private readonly List<GameSession> _lobbies = [];
    private readonly List<OutboxMessage> _outbox = [];
    private readonly List<OutboxMessage> _resolutions = [];

    public MatchmakingHandlersTests()
    {
        _queue
            .Setup(x => x.AddOutboxMessage(It.IsAny<OutboxMessage>()))
            .Callback<OutboxMessage>(_resolutions.Add);
        _queue
            .Setup(x => x.Add(It.IsAny<MatchmakingQueueEntry>()))
            .Callback<MatchmakingQueueEntry>(_added.Add);
        _queue
            .Setup(x => x.GetNewGamePlusLevelAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(2);
        _sessions.Setup(x => x.Add(It.IsAny<GameSession>())).Callback<GameSession>(_lobbies.Add);
        _sessions
            .Setup(x => x.AddOutboxMessage(It.IsAny<OutboxMessage>()))
            .Callback<OutboxMessage>(_outbox.Add);
        _sessions
            .Setup(x =>
                x.FindOpenSessionIdForHeroAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync((Guid?)null);
    }

    // ---- start

    [Fact]
    public async Task Start_PutsTheHeroInTheQueueWithItsRank()
    {
        Hero hero = HeroOf(dungeonLevel: 3);
        SetupHero(hero);

        MatchmakingStatus status = await Start(hero);

        status.Searching.Should().BeTrue();
        status.HeroId.Should().Be(hero.Id);
        MatchmakingQueueEntry entry = _added.Single();
        entry.Status.Should().Be(MatchmakingQueueStatus.Waiting);
        entry.RankAtEntry.Should().Be(3);
        entry.NewGamePlusLevelAtEntry.Should().Be(2);
        entry.EnteredAt.Should().Be(Now);
    }

    [Fact]
    public async Task Start_AgainWithTheSameHero_ChangesNothing()
    {
        Hero hero = HeroOf();
        var waiting = new MatchmakingQueueEntry
        {
            HeroId = hero.Id,
            PlayerId = hero.PlayerId,
            EnteredAt = Now.AddSeconds(-5),
        };
        _queue
            .Setup(x => x.GetWaitingForPlayerAsync(hero.PlayerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(waiting);

        MatchmakingStatus status = await Start(hero);

        status.Searching.Should().BeTrue();
        status.SearchingSince.Should().Be(waiting.EnteredAt);
        _added.Should().BeEmpty();
    }

    [Fact]
    public async Task Start_WithAnotherHeroWhileSearching_IsRefused()
    {
        Hero hero = HeroOf();
        _queue
            .Setup(x => x.GetWaitingForPlayerAsync(hero.PlayerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new MatchmakingQueueEntry { HeroId = Guid.NewGuid(), PlayerId = hero.PlayerId }
            );

        var act = () => Start(hero);

        (await act.Should().ThrowAsync<ConflictException>()).WithMessage("*another hero*");
        _added.Should().BeEmpty();
    }

    [Fact]
    public async Task Start_HeroAlreadyInASession_IsRefusedWithThatSession()
    {
        Hero hero = HeroOf();
        SetupHero(hero);
        Guid other = Guid.NewGuid();
        _sessions
            .Setup(x => x.FindOpenSessionIdForHeroAsync(hero.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(other);

        var act = () => Start(hero);

        (await act.Should().ThrowAsync<HeroAlreadyInSessionException>())
            .Which.ActiveSessionId.Should()
            .Be(other);
        _added.Should().BeEmpty();
    }

    [Fact]
    public async Task Start_UnknownOrForeignHero_IsNotFound()
    {
        var act = () => Start(HeroOf());

        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    // ---- cancel

    [Fact]
    public async Task Cancel_LeavesTheQueue()
    {
        var waiting = Entry(13);
        Guid player = waiting.PlayerId;
        _queue
            .Setup(x => x.LockWaitingForCancellationAsync(player, It.IsAny<CancellationToken>()))
            .ReturnsAsync(waiting);

        MatchmakingStatus status = await new CancelMatchmakingCommandHandler(
            _queue.Object,
            _clock
        ).Handle(new CancelMatchmakingCommand(player), _token);

        status.Searching.Should().BeFalse();
        waiting.Status.Should().Be(MatchmakingQueueStatus.Cancelled);
        waiting.LeftAt.Should().Be(Now);
        var row = ContextEvents.Read(_resolutions.Single(), "P11", waiting.Id);
        row.GetProperty("queue_entry_id").GetGuid().Should().Be(waiting.Id);
        row.GetProperty("outcome").GetString().Should().Be("cancelled");
        row.GetProperty("resolved_at").GetDateTimeOffset().Should().Be(Now);
        row.TryGetProperty("game_session_id", out _).Should().BeFalse();
        row.TryGetProperty("group_id", out _).Should().BeFalse();
        StatisticsMessages
            .MatchmakingResolved(waiting)
            .Body.Should()
            .Equal(_resolutions.Single().Body);
    }

    [Fact]
    public async Task Cancel_WithNoSearch_IsHarmless()
    {
        MatchmakingStatus status = await new CancelMatchmakingCommandHandler(
            _queue.Object,
            _clock
        ).Handle(new CancelMatchmakingCommand(Guid.NewGuid()), _token);

        status.Searching.Should().BeFalse();
        _resolutions.Should().BeEmpty();
    }

    // ---- form

    [Fact]
    public async Task Form_FourWaitingHeroes_BecomeALobbyOwnedByTheLongestWaiting()
    {
        MatchmakingQueueEntry[] waiting =
        [
            .. Enumerable.Range(0, 4).Select(i => Entry(waitedSeconds: 10 + i)),
        ];
        SetupQueue(waiting);

        IReadOnlyList<FormedMatch> matches = await Form();

        FormedMatch match = matches.Single();
        match.PlayerIds.Should().BeEquivalentTo(waiting.Select(entry => entry.PlayerId));
        GameSession lobby = _lobbies.Single();
        lobby.Id.Should().Be(match.SessionId);
        lobby.Status.Should().Be(GameSessionStatus.Lobby);
        lobby.Members.Should().HaveCount(4);
        lobby.InviteCode.Should().NotBeNull();
        MatchmakingQueueEntry longest = waiting.OrderBy(entry => entry.EnteredAt).First();
        lobby.OwnerPlayerId.Should().Be(longest.PlayerId);
        lobby.CreatorPlayerId.Should().Be(longest.PlayerId);
        waiting
            .Should()
            .OnlyContain(entry =>
                entry.Status == MatchmakingQueueStatus.Matched
                && entry.GroupId == lobby.MatchmakingGroupId
            );
        _queue.Verify(
            x =>
                x.AddGroup(
                    It.Is<MatchmakingGroup>(g =>
                        g.Id == lobby.MatchmakingGroupId
                        && g.MinNewGamePlusLevel <= g.MaxNewGamePlusLevel
                    )
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task Form_AnnouncesEveryMemberToTheLeaderboard()
    {
        MatchmakingQueueEntry[] waiting =
        [
            .. Enumerable.Range(0, 4).Select(i => Entry(waitedSeconds: 10 + i)),
        ];
        SetupQueue(waiting);

        await Form();

        _resolutions.Should().HaveCount(4);
        var lobby = _lobbies.Single();
        foreach (var resolution in _resolutions)
        {
            var row = ContextEvents.Read(resolution, "P11", lobby.Id);
            var ticket = waiting.Single(entry =>
                entry.Id == row.GetProperty("queue_entry_id").GetGuid()
            );
            row.GetProperty("outcome").GetString().Should().Be("matched");
            row.GetProperty("game_session_id").GetGuid().Should().Be(lobby.Id);
            row.GetProperty("group_id").GetGuid().Should().Be(lobby.MatchmakingGroupId!.Value);
            row.GetProperty("player_id").GetGuid().Should().Be(ticket.PlayerId);
            row.GetProperty("hero_id").GetGuid().Should().Be(ticket.HeroId);
            row.GetProperty("entered_at").GetDateTimeOffset().Should().Be(ticket.EnteredAt);
            row.GetProperty("rank_at_entry").GetInt32().Should().Be(ticket.RankAtEntry);
            resolution.TransactionId.Should().Be(_outbox[0].TransactionId);
        }
        _resolutions.Concat(_outbox).Select(m => m.MessageId).Should().OnlyHaveUniqueItems();
        _outbox.Should().HaveCount(4);
        GameEventEnvelope[] envelopes =
        [
            .. _outbox.Select(message => GameEventEnvelope.Parser.ParseFrom(message.Body)),
        ];
        envelopes.Should().OnlyContain(envelope => GameEventContract.Validate(envelope).Count == 0);
        envelopes.Select(e => e.MessageId).Should().OnlyHaveUniqueItems();
        envelopes.Select(e => e.TransactionId).Distinct().Should().ContainSingle();
        envelopes
            .Select(e => e.ParticipantJoined.GameSessionId)
            .Distinct()
            .Should()
            .ContainSingle();
        envelopes.Count(envelope => envelope.ParticipantJoined.IsCreator).Should().Be(1);
        var fields = envelopes.Select(e =>
            ParticipantJoinedFields.Parser.ParseFrom(e.ParticipantJoined.ToByteArray())
        );
        fields.Should().OnlyContain(f => f.Origin == "matchmaking" && f.TransitionSeq == 1);
        envelopes
            .Select(envelope => envelope.ParticipantJoined.Actor.PlayerId)
            .Should()
            .BeEquivalentTo(waiting.Select(entry => entry.PlayerId.ToString("D")));
    }

    [Fact]
    public async Task Form_NobodyFitsYet_FormsNothing()
    {
        SetupQueue([Entry(waitedSeconds: 3), Entry(waitedSeconds: 2)]);

        (await Form()).Should().BeEmpty();

        _lobbies.Should().BeEmpty();
    }

    [Fact]
    public async Task Form_AnotherInstanceHoldsTheQueue_DoesNothing()
    {
        _queue
            .Setup(x => x.TryLockWaitingAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<MatchmakingQueueEntry>?)null);

        (await Form()).Should().BeEmpty();

        _sessions.Verify(x => x.Add(It.IsAny<GameSession>()), Times.Never);
    }

    [Fact]
    public async Task Form_AStaleSearch_ExpiresAndIsNotGrouped()
    {
        MatchmakingQueueEntry stale = Entry(waitedSeconds: 301);
        MatchmakingQueueEntry[] fresh =
        [
            .. Enumerable.Range(0, 4).Select(i => Entry(waitedSeconds: 10 + i)),
        ];
        SetupQueue([stale, .. fresh]);

        IReadOnlyList<FormedMatch> matches = await Form();

        stale.Status.Should().Be(MatchmakingQueueStatus.Expired);
        var expired = ContextEvents.Read(
            _resolutions.Single(m => m.TransactionId == stale.Id),
            "P11",
            stale.Id
        );
        expired.GetProperty("outcome").GetString().Should().Be("expired");
        expired.TryGetProperty("group_id", out _).Should().BeFalse();
        matches.Single().PlayerIds.Should().NotContain(stale.PlayerId);
    }

    [Fact]
    public async Task Form_AHeroDeletedWhileWaiting_IsDroppedNotGrouped()
    {
        MatchmakingQueueEntry gone = Entry(waitedSeconds: 60);
        gone.Hero.IsDeleted = true;
        MatchmakingQueueEntry[] fresh =
        [
            .. Enumerable.Range(0, 4).Select(i => Entry(waitedSeconds: 10 + i)),
        ];
        SetupQueue([gone, .. fresh]);

        IReadOnlyList<FormedMatch> matches = await Form();

        gone.Status.Should().Be(MatchmakingQueueStatus.Cancelled);
        matches.Single().PlayerIds.Should().NotContain(gone.PlayerId);
    }

    [Fact]
    public async Task Form_AHeroThatEnteredASessionMeanwhile_IsDropped()
    {
        MatchmakingQueueEntry busy = Entry(waitedSeconds: 60);
        _sessions
            .Setup(x => x.FindOpenSessionIdForHeroAsync(busy.HeroId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Guid.NewGuid());
        SetupQueue([busy]);

        await Form();

        busy.Status.Should().Be(MatchmakingQueueStatus.Cancelled);
        var dropped = ContextEvents.Read(_resolutions.Single(), "P11", busy.Id);
        dropped.GetProperty("outcome").GetString().Should().Be("cancelled");
    }

    [Theory]
    [InlineData(MatchmakingQueueStatus.Cancelled, -11)]
    [InlineData(MatchmakingQueueStatus.Matched, 0)]
    [InlineData(MatchmakingQueueStatus.Waiting, 0)]
    public void InvalidOrIncompleteResolutionIsRejected(string state, int offset)
    {
        var ticket = Entry(10);
        ticket.LeftAt = Now.AddSeconds(offset);
        ticket.Status = state;
        Action action = () => StatisticsMessages.MatchmakingResolved(ticket);
        action.Should().Throw<InvalidOperationException>();
    }

    // ---- helpers

    private Task<MatchmakingStatus> Start(Hero hero) =>
        new StartMatchmakingCommandHandler(
            _queue.Object,
            _sessions.Object,
            new DungeonLevelHeroRankProvider(),
            _clock
        ).Handle(new StartMatchmakingCommand(hero.PlayerId, hero.Id), _token);

    private Task<IReadOnlyList<FormedMatch>> Form() =>
        new FormMatchmakingGroupsCommandHandler(
            _queue.Object,
            _sessions.Object,
            new MatchmakingRules(),
            _clock
        ).Handle(new FormMatchmakingGroupsCommand(), _token);

    private void SetupHero(Hero hero) =>
        _sessions
            .Setup(x =>
                x.GetActiveHeroForUpdateAsync(hero.Id, hero.PlayerId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(hero);

    private void SetupQueue(IReadOnlyList<MatchmakingQueueEntry> entries) =>
        _queue
            .Setup(x => x.TryLockWaitingAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(entries);

    private static Hero HeroOf(int dungeonLevel = 1) =>
        new()
        {
            Id = Guid.NewGuid(),
            PlayerId = Guid.NewGuid(),
            Name = "Hero",
            ClassCode = "mage",
            Level = 1,
            DungeonLevel = dungeonLevel,
        };

    private static MatchmakingQueueEntry Entry(int waitedSeconds)
    {
        Hero hero = HeroOf();
        return new MatchmakingQueueEntry
        {
            Id = Guid.NewGuid(),
            PlayerId = hero.PlayerId,
            HeroId = hero.Id,
            Hero = hero,
            Status = MatchmakingQueueStatus.Waiting,
            RankAtEntry = 1,
            NewGamePlusLevelAtEntry = 0,
            EnteredAt = Now.AddSeconds(-waitedSeconds),
        };
    }
}
