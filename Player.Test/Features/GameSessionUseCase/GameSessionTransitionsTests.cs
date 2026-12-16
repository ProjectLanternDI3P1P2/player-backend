using FluentAssertions;
using Moq;
using Player.Application.Features.GameSessionUseCase;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;

namespace Player.Test.Features.GameSessionUseCase;

public sealed class GameSessionTransitionsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(GameSessionStatus.Lobby, GameSessionStatus.Active)]
    [InlineData(GameSessionStatus.Active, GameSessionStatus.Paused)]
    [InlineData(GameSessionStatus.Paused, GameSessionStatus.Active)]
    public void Apply_AnAllowedTransition_ChangesTheStatusAndRecordsTheFact(
        GameSessionStatus source,
        GameSessionStatus target
    )
    {
        var repository = new Mock<IGameSessionRepository>();
        GameSession session = SessionIn(source);

        GameSessionTransitions.Apply(repository.Object, session, target, "Cause", "actor", Now);

        session.Status.Should().Be(target);
        session.LastActiveAt.Should().Be(Now);
        repository.Verify(
            x =>
                x.AddTransition(
                    It.Is<GameSessionTransition>(transition =>
                        transition.SessionId == session.Id
                        && transition.SourceStatus == source
                        && transition.TargetStatus == target
                        && transition.Cause == "Cause"
                        && transition.Actor == "actor"
                        && transition.OccurredAt == Now
                    )
                ),
            Times.Once
        );
    }

    [Theory]
    [InlineData(GameSessionStatus.Completed, GameSessionStatus.Active)]
    [InlineData(GameSessionStatus.Defeated, GameSessionStatus.Active)]
    [InlineData(GameSessionStatus.Failed, GameSessionStatus.Active)]
    [InlineData(GameSessionStatus.Abandoned, GameSessionStatus.Active)]
    [InlineData(GameSessionStatus.Lobby, GameSessionStatus.Paused)]
    [InlineData(GameSessionStatus.Paused, GameSessionStatus.Pending)]
    [InlineData(GameSessionStatus.Active, GameSessionStatus.Lobby)]
    public void Apply_AnInvalidTransition_IsRefusedAndLeavesTheSessionUntouched(
        GameSessionStatus source,
        GameSessionStatus target
    )
    {
        var repository = new Mock<IGameSessionRepository>();
        GameSession session = SessionIn(source);

        Action action = () =>
            GameSessionTransitions.Apply(repository.Object, session, target, "Cause", "actor", Now);

        InvalidSessionTransitionException exception = action
            .Should()
            .Throw<InvalidSessionTransitionException>()
            .Which;
        exception.SessionId.Should().Be(session.Id);
        exception.SourceStatus.Should().Be(source);
        exception.TargetStatus.Should().Be(target);
        session.Status.Should().Be(source);
        session.LastActiveAt.Should().BeNull();
        repository.Verify(x => x.AddTransition(It.IsAny<GameSessionTransition>()), Times.Never);
    }

    [Theory]
    [InlineData(GameSessionStatus.Completed)]
    [InlineData(GameSessionStatus.Defeated)]
    [InlineData(GameSessionStatus.Abandoned)]
    [InlineData(GameSessionStatus.Failed)]
    public void Apply_ATerminalTarget_IsRefusedBecauseOnlyCloseEndsASession(
        GameSessionStatus target
    )
    {
        var repository = new Mock<IGameSessionRepository>();
        GameSession session = SessionIn(GameSessionStatus.Active);

        Action action = () =>
            GameSessionTransitions.Apply(repository.Object, session, target, "Cause", "actor", Now);

        action.Should().Throw<ArgumentException>();
        session.Status.Should().Be(GameSessionStatus.Active);
        session.EndedAt.Should().BeNull();
        repository.Verify(x => x.AddTransition(It.IsAny<GameSessionTransition>()), Times.Never);
    }

    [Fact]
    public void Apply_AnInvalidTransition_IsAConflict()
    {
        var repository = new Mock<IGameSessionRepository>();

        Action action = () =>
            GameSessionTransitions.Apply(
                repository.Object,
                SessionIn(GameSessionStatus.Completed),
                GameSessionStatus.Active,
                "Cause",
                "actor",
                Now
            );

        action.Should().Throw<ConflictException>();
    }

    private static GameSession SessionIn(GameSessionStatus status) =>
        new()
        {
            Id = Guid.NewGuid(),
            Status = status,
            Mode = "Solo",
        };
}
