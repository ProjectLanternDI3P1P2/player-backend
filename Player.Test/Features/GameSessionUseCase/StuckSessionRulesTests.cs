using FluentAssertions;
using Player.Application.Features.GameSessionUseCase.StuckSessions;
using Player.Domain.Entities;
using Player.Domain.Enums;

namespace Player.Test.Features.GameSessionUseCase;

public sealed class StuckSessionRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset InactiveSince = Now.AddMinutes(-30);

    [Theory]
    [InlineData(GameSessionStatus.Pending)]
    [InlineData(GameSessionStatus.Active)]
    public void IsStuck_CandidateStatusInactiveBeyondThreshold_ReturnsTrue(GameSessionStatus status)
    {
        GameSession session = Session(status, lastActiveAt: Now.AddMinutes(-31));

        StuckSessionRules.IsStuck(session, InactiveSince).Should().BeTrue();
    }

    [Fact]
    public void IsStuck_RecentActivity_ReturnsFalse()
    {
        GameSession session = Session(GameSessionStatus.Active, lastActiveAt: Now.AddMinutes(-5));

        StuckSessionRules.IsStuck(session, InactiveSince).Should().BeFalse();
    }

    [Theory]
    [InlineData(GameSessionStatus.Lobby)]
    [InlineData(GameSessionStatus.Failed)]
    [InlineData(GameSessionStatus.Completed)]
    [InlineData(GameSessionStatus.Abandoned)]
    [InlineData(GameSessionStatus.Paused)]
    [InlineData(GameSessionStatus.Defeated)]
    public void IsStuck_StatusThatCannotBeStuck_ReturnsFalse(GameSessionStatus status)
    {
        GameSession session = Session(status, lastActiveAt: Now.AddHours(-2));

        StuckSessionRules.IsStuck(session, InactiveSince).Should().BeFalse();
    }

    [Fact]
    public void IsStuck_NoActivityDate_ReturnsTrue()
    {
        GameSession session = Session(GameSessionStatus.Active);

        StuckSessionRules.IsStuck(session, InactiveSince).Should().BeTrue();
    }

    [Fact]
    public void IsStuck_FallsBackToStartedAt_WhenLastActiveAtIsNull()
    {
        GameSession session = Session(GameSessionStatus.Active, startedAt: Now.AddHours(-1));

        StuckSessionRules.IsStuck(session, InactiveSince).Should().BeTrue();
    }

    private static GameSession Session(
        GameSessionStatus status,
        DateTimeOffset? lastActiveAt = null,
        DateTimeOffset? startedAt = null
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            Status = status,
            Mode = "Solo",
            LastActiveAt = lastActiveAt,
            StartedAt = startedAt,
        };
}
