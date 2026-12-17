using Player.Domain.Entities;
using Player.Domain.Enums;

namespace Player.Application.Features.GameSessionUseCase.StuckSessions;

/// <summary>
/// US-PLAYER-18. A session is stuck when it is Pending or Active and its last activity
/// (LastActiveAt, else StartedAt) is older than the threshold. A session without any activity
/// date is stuck. Paused is excluded because a pause is expected inactivity.
/// GameSessionRepository.StuckSessions translates the same rule to SQL; keep both aligned.
/// </summary>
public static class StuckSessionRules
{
    public static DateTimeOffset InactiveSince(DateTimeOffset now, StuckSessionsOptions options) =>
        now.AddMinutes(-options.InactivityThresholdMinutes);

    public static bool CanBeStuck(GameSessionStatus status) =>
        status is GameSessionStatus.Pending or GameSessionStatus.Active;

    public static DateTimeOffset? LastActivity(GameSession session) =>
        session.LastActiveAt ?? session.StartedAt;

    public static bool IsStuck(GameSession session, DateTimeOffset inactiveSince) =>
        session.EndedAt is null
        && CanBeStuck(session.Status)
        && (LastActivity(session) is not { } lastActivity || lastActivity < inactiveSince);
}
