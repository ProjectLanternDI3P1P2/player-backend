using Player.Application.Features.GameSessionUseCase.StuckSessions;
using Player.Domain.Entities;

namespace Player.Application.Features.GameSessionUseCase.ListStuckSessions;

public sealed record StuckSessionReport(
    DateTimeOffset GeneratedAt,
    int InactivityThresholdMinutes,
    int TotalCount,
    IReadOnlyList<StuckSessionSummary> Sessions
);

public sealed record StuckSessionSummary(
    Guid SessionId,
    string Status,
    string Mode,
    Guid CreatorPlayerId,
    Guid? DungeonRunId,
    DateTimeOffset? StartedAt,
    DateTimeOffset? LastActiveAt,
    long? InactiveForSeconds,
    IReadOnlyList<Guid> BlockedHeroIds
)
{
    public static StuckSessionSummary From(GameSession session, DateTimeOffset now)
    {
        DateTimeOffset? lastActivity = StuckSessionRules.LastActivity(session);
        return new StuckSessionSummary(
            session.Id,
            session.Status.ToString(),
            session.Mode,
            session.CreatorPlayerId,
            session.DungeonRunId,
            session.StartedAt,
            session.LastActiveAt,
            lastActivity is { } last ? (long?)Math.Max(0, (long)(now - last).TotalSeconds) : null,
            session
                .Members.Where(member => member.LeftAt is null)
                .Select(member => member.HeroId)
                .Order()
                .ToArray()
        );
    }
}
