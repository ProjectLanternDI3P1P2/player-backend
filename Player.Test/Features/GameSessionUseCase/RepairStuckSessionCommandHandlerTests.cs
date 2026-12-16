using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;
using Player.Application.Features.GameSessionUseCase.RepairStuckSession;
using Player.Application.Features.GameSessionUseCase.StuckSessions;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Test.Features.GameSessionUseCase;

public sealed class RepairStuckSessionCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private readonly Mock<IGameSessionRepository> _repository = new();
    private readonly RepairStuckSessionCommandHandler _handler;

    public RepairStuckSessionCommandHandlerTests()
    {
        _handler = new RepairStuckSessionCommandHandler(
            _repository.Object,
            Mock.Of<IClock>(clock => clock.UtcNow == Now),
            Options.Create(new StuckSessionsOptions { InactivityThresholdMinutes = 30 }),
            Mock.Of<Serilog.ILogger>()
        );
    }

    [Fact]
    public async Task Handle_StuckActiveSession_FailsItAndTracesTheOperator()
    {
        GameSession session = Session(GameSessionStatus.Active, Now.AddHours(-2));

        RepairStuckSessionResult result = await _handler.Handle(
            new RepairStuckSessionCommand(session.Id, "ops-1", "  Dungeon outage  "),
            TestContext.Current.CancellationToken
        );

        session.Status.Should().Be(GameSessionStatus.Failed);
        session.TerminationReason.Should().Be("OperatorRepair: Dungeon outage");
        session.EndedAt.Should().Be(Now);
        session
            .Members.Should()
            .OnlyContain(member =>
                member.MemberStatus == GameSessionMemberStatus.Left && member.LeftAt == Now
            );
        _repository.Verify(
            x =>
                x.AddTransition(
                    It.Is<GameSessionTransition>(transition =>
                        transition.Actor == "operator:ops-1"
                        && transition.Cause == "OperatorRepair: Dungeon outage"
                        && transition.SourceStatus == GameSessionStatus.Active
                        && transition.TargetStatus == GameSessionStatus.Failed
                    )
                ),
            Times.Once
        );
        result.PreviousStatus.Should().Be("Active");
        result.RepairedBy.Should().Be("operator:ops-1");
    }

    [Fact]
    public async Task Handle_SessionWithoutActivityDate_IsRepaired()
    {
        GameSession session = Session(GameSessionStatus.Pending, lastActiveAt: null);

        await _handler.Handle(
            new RepairStuckSessionCommand(session.Id, "ops-1", "Dungeon outage"),
            TestContext.Current.CancellationToken
        );

        session.Status.Should().Be(GameSessionStatus.Failed);
    }

    [Fact]
    public async Task Handle_UnknownSession_ThrowsKeyNotFound()
    {
        Func<Task> act = () =>
            _handler.Handle(
                new RepairStuckSessionCommand(Guid.NewGuid(), "ops-1", "Dungeon outage"),
                TestContext.Current.CancellationToken
            );

        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task Handle_RecentlyActiveSession_ThrowsConflictAndChangesNothing()
    {
        GameSession session = Session(GameSessionStatus.Active, Now.AddMinutes(-5));

        Func<Task> act = () =>
            _handler.Handle(
                new RepairStuckSessionCommand(session.Id, "ops-1", "Dungeon outage"),
                TestContext.Current.CancellationToken
            );

        await act.Should().ThrowAsync<ConflictException>();
        session.Status.Should().Be(GameSessionStatus.Active);
        _repository.Verify(x => x.AddTransition(It.IsAny<GameSessionTransition>()), Times.Never);
    }

    [Fact]
    public async Task Handle_LobbySession_ThrowsConflict()
    {
        GameSession session = Session(GameSessionStatus.Lobby, Now.AddHours(-2));

        Func<Task> act = () =>
            _handler.Handle(
                new RepairStuckSessionCommand(session.Id, "ops-1", "Dungeon outage"),
                TestContext.Current.CancellationToken
            );

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Handle_AlreadyTerminatedSession_ThrowsConflict()
    {
        GameSession session = Session(GameSessionStatus.Failed, Now.AddHours(-2));
        session.EndedAt = Now.AddHours(-1);

        Func<Task> act = () =>
            _handler.Handle(
                new RepairStuckSessionCommand(session.Id, "ops-1", "Dungeon outage"),
                TestContext.Current.CancellationToken
            );

        await act.Should().ThrowAsync<ConflictException>();
    }

    private GameSession Session(GameSessionStatus status, DateTimeOffset? lastActiveAt)
    {
        Guid heroId = Guid.NewGuid();
        var session = new GameSession
        {
            Id = Guid.NewGuid(),
            Status = status,
            Mode = "Solo",
            LastActiveAt = lastActiveAt,
            Members =
            [
                new GameSessionMember
                {
                    HeroId = heroId,
                    Hero = new Hero
                    {
                        Id = heroId,
                        Name = "Brann",
                        ClassCode = "warrior",
                        Level = 1,
                    },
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
