using FluentAssertions;
using Leaderboard.Contracts.Collection.V1;
using Moq;
using Player.Application.Features.GameSessionUseCase.AbandonSession;
using Player.Application.Features.GameSessionUseCase.CloseEndedRun;
using Player.Application.Ports;
using Player.Application.Statistics;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Test.Features.GameSessionUseCase;

public sealed class CloseEndedRunCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 16, 0, 0, TimeSpan.Zero);
    private readonly Mock<IGameSessionRepository> _repository = new();
    private readonly CloseEndedRunCommandHandler _handler;

    public CloseEndedRunCommandHandlerTests()
    {
        _handler = new CloseEndedRunCommandHandler(
            _repository.Object,
            Mock.Of<IClock>(clock => clock.UtcNow == Now)
        );
    }

    [Theory]
    [InlineData(RunOutcome.Won, GameSessionStatus.Completed, "Victory")]
    [InlineData(RunOutcome.Lost, GameSessionStatus.Defeated, "Defeat")]
    [InlineData(RunOutcome.Abandoned, GameSessionStatus.Abandoned, "PlayerAbandoned")]
    public async Task Handle_EndOfTheSessionRun_ClosesTheSessionAndReleasesTheHero(
        RunOutcome outcome,
        GameSessionStatus expectedStatus,
        string expectedCause
    )
    {
        GameSession session = ActiveSession();

        await _handler.Handle(End(session, outcome), TestContext.Current.CancellationToken);

        var message = _repository
            .Invocations.SelectMany(call => call.Arguments)
            .OfType<OutboxMessage>()
            .Single();
        var fact = GameEventEnvelope.Parser.ParseFrom(message.Body).DungeonProgressRecorded;
        fact.Eligible.Should().Be(outcome == RunOutcome.Won);
        fact.Reason.Should()
            .Be(
                outcome switch
                {
                    RunOutcome.Won => "victory",
                    RunOutcome.Lost => "defeat",
                    _ => "abandoned",
                }
            );
        session.ProgressionRecorded.Should().BeTrue();
        session.Members.Single().DungeonLevelAfter.Should().Be(outcome == RunOutcome.Won ? 2 : 1);
        session.Members.Single().Hero.DungeonLevel.Should().Be(outcome == RunOutcome.Won ? 2 : 1);
        session.Status.Should().Be(expectedStatus);
        session.TerminationReason.Should().Be(expectedCause);
        session.EndedAt.Should().Be(Now);
        session.Members.Single().MemberStatus.Should().Be(GameSessionMemberStatus.Left);
    }

    [Fact]
    public async Task Abandon_ConfirmedByDungeon_ReleasesTheHeroBeforeTheEventArrives()
    {
        GameSession session = ActiveSession();
        var dungeon = new Mock<IDungeonRunAbandoner>();
        CancellationToken token = TestContext.Current.CancellationToken;
        dungeon
            .Setup(x => x.AbandonRunAsync(session.Id, session.DungeonRunId!.Value, token))
            .ReturnsAsync(true);
        var abandon = new AbandonSessionCommandHandler(
            _repository.Object,
            dungeon.Object,
            Mock.Of<IClock>(clock => clock.UtcNow == Now)
        );
        var command = new AbandonSessionCommand(session.CreatorPlayerId, session.Id);

        var result = await abandon.Handle(command, token);

        result.State.Should().Be("Abandoned");
        session.Members.Single().IsPresent.Should().BeFalse();
        session.Members.Single().DungeonLevelAfter.Should().Be(1);
        await abandon.Handle(command, token);
        await _handler.Handle(End(session, RunOutcome.Abandoned), token);
        _repository.Verify(x => x.AddOutboxMessage(It.IsAny<OutboxMessage>()), Times.Once);
        dungeon.Verify(
            x => x.AbandonRunAsync(session.Id, session.DungeonRunId!.Value, token),
            Times.Once
        );
        _repository.Verify(x => x.AddTransition(It.IsAny<GameSessionTransition>()), Times.Once);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Abandon_WhenNotAuthorizedOrNotConfirmed_KeepsTheHeroInTheRun(bool isCreator)
    {
        GameSession session = ActiveSession();
        var dungeon = new Mock<IDungeonRunAbandoner>();
        CancellationToken token = TestContext.Current.CancellationToken;
        dungeon
            .Setup(x => x.AbandonRunAsync(session.Id, session.DungeonRunId!.Value, token))
            .ReturnsAsync(false);
        var abandon = new AbandonSessionCommandHandler(
            _repository.Object,
            dungeon.Object,
            Mock.Of<IClock>()
        );
        var command = new AbandonSessionCommand(
            isCreator ? session.CreatorPlayerId : Guid.NewGuid(),
            session.Id
        );

        Func<Task> act = () => abandon.Handle(command, token);

        await act.Should().ThrowAsync<ConflictException>();
        session.Status.Should().Be(GameSessionStatus.Active);
        session.Members.Single().IsPresent.Should().BeTrue();
        dungeon.Verify(
            x => x.AbandonRunAsync(session.Id, session.DungeonRunId!.Value, token),
            isCreator ? Times.Once() : Times.Never()
        );
    }

    [Fact]
    public async Task Handle_AnotherRunOfTheSession_ChangesNothing()
    {
        GameSession session = ActiveSession();

        await _handler.Handle(
            End(session, RunOutcome.Lost) with
            {
                DungeonRunId = Guid.NewGuid(),
            },
            TestContext.Current.CancellationToken
        );

        session.Status.Should().Be(GameSessionStatus.Active);
        _repository.Verify(x => x.AddTransition(It.IsAny<GameSessionTransition>()), Times.Never);
    }

    [Fact]
    public async Task Handle_UnknownSession_ChangesNothing()
    {
        await _handler.Handle(
            new CloseEndedRunCommand(
                Guid.NewGuid(),
                Guid.NewGuid(),
                RunOutcome.Lost,
                1,
                Now,
                new HashSet<DungeonParticipant>()
            ),
            TestContext.Current.CancellationToken
        );

        _repository.Verify(x => x.AddTransition(It.IsAny<GameSessionTransition>()), Times.Never);
    }

    [Fact]
    public async Task Handle_DeliveredTwice_ClosesTheSessionOnce()
    {
        GameSession session = ActiveSession();
        CloseEndedRunCommand command = End(session, RunOutcome.Won);

        await _handler.Handle(command, TestContext.Current.CancellationToken);
        await _handler.Handle(command, TestContext.Current.CancellationToken);

        session.Members.Single().Hero.DungeonLevel.Should().Be(2);
        _repository.Verify(x => x.AddTransition(It.IsAny<GameSessionTransition>()), Times.Once);
    }

    [Theory]
    [InlineData(true, true, 4)]
    [InlineData(false, false, 4)]
    [InlineData(false, true, 3)]
    public async Task Handle_OnlyHeroesStillPresentAtFourthBossProgress(
        bool left,
        bool included,
        uint floor
    )
    {
        GameSession session = ActiveSession();
        GameSessionMember member = session.Members.Single();
        if (left)
            member.LeftAt = Now.AddMinutes(-1);
        CloseEndedRunCommand command = End(session, RunOutcome.Won) with
        {
            FinalFloorNumber = floor,
        };
        if (!included)
            command = command with { Participants = new HashSet<DungeonParticipant>() };

        await _handler.Handle(command, TestContext.Current.CancellationToken);

        member.Hero.DungeonLevel.Should().Be(1);
        member.DungeonLevelAfter.Should().Be(1);
        var message = _repository
            .Invocations.SelectMany(call => call.Arguments)
            .OfType<OutboxMessage>()
            .Single();
        var progress = GameEventEnvelope.Parser.ParseFrom(message.Body).DungeonProgressRecorded;
        progress.Reason.Should().Be(left ? "left" : "not_winner");
        progress.Eligible.Should().BeFalse();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Handle_DepartureAtOrAfterVictoryBeforeDelivery_PreservesTheWin(
        int minutesBeforeDelivery
    )
    {
        GameSession session = ActiveSession();
        GameSessionMember member = session.Members.Single();
        member.MemberStatus = GameSessionMemberStatus.Left;
        member.LeftAt = Now.AddMinutes(-1);
        CloseEndedRunCommand command = End(session, RunOutcome.Won) with
        {
            OccurredAt = Now.AddMinutes(-minutesBeforeDelivery),
        };
        await _handler.Handle(command, TestContext.Current.CancellationToken);

        member.Hero.DungeonLevel.Should().Be(2);
        member.DungeonLevelAfter.Should().Be(2);
    }

    [Fact]
    public async Task Handle_LegacySessionClosesWithoutBackfillingWins()
    {
        GameSession session = ActiveSession();
        session.DungeonLevel = null;
        await _handler.Handle(End(session, RunOutcome.Won), TestContext.Current.CancellationToken);

        session.Status.Should().Be(GameSessionStatus.Completed);
        session.Members.Single().Hero.DungeonLevel.Should().Be(1);
        session.ProgressionRecorded.Should().BeFalse();
        _repository.Verify(x => x.AddOutboxMessage(It.IsAny<OutboxMessage>()), Times.Never);
    }

    private static CloseEndedRunCommand End(GameSession session, RunOutcome outcome) =>
        new(
            session.Id,
            session.DungeonRunId!.Value,
            outcome,
            4,
            Now,
            session
                .Members.Select(member => new DungeonParticipant(
                    member.HeroId,
                    member.Hero.PlayerId
                ))
                .ToHashSet()
        );

    private GameSession ActiveSession()
    {
        Guid runId = Guid.NewGuid();
        Guid ownerId = Guid.NewGuid();
        GameSession session = new()
        {
            Id = Guid.NewGuid(),
            CreatorPlayerId = ownerId,
            OwnerPlayerId = ownerId,
            Status = GameSessionStatus.Active,
            Mode = "Solo",
            DungeonRunId = runId,
            DungeonLevel = 1,
            Members =
            [
                new GameSessionMember
                {
                    HeroId = Guid.NewGuid(),
                    Hero = new Hero { PlayerId = Guid.NewGuid() },
                    DungeonRunId = runId,
                    DungeonLevelAtStart = 1,
                    MemberStatus = GameSessionMemberStatus.Active,
                },
            ],
        };
        _repository
            .Setup(x => x.GetByIdForUpdateAsync(session.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);
        return session;
    }
}
