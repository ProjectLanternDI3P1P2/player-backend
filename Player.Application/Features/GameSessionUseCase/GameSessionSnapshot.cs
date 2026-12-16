using Player.Domain.Entities;

namespace Player.Application.Features.GameSessionUseCase;

/// <summary>
/// What a participant reads of a session: its state, heroes, dungeon reference and timestamps.
/// <see cref="FailureReason"/> holds the termination reason of any terminal state (victory,
/// defeat, abandonment or failure) and stays null while the session is open.
/// </summary>
public sealed record GameSessionSnapshot(
    Guid SessionId,
    Guid CreatorPlayerId,
    string State,
    string Mode,
    IReadOnlyList<SessionHero> Members,
    Guid? DungeonRunId,
    string? DungeonSeed,
    string? FailureReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? LastActiveAt,
    DateTimeOffset? EndedAt,
    bool AlreadyExists,
    int? DungeonLevel = null
)
{
    public static GameSessionSnapshot From(GameSession session, bool alreadyExists = false) =>
        new(
            session.Id,
            session.CreatorPlayerId,
            session.Status.ToString(),
            session.Mode,
            session.Members.Select(member => SessionHero.From(member.Hero)).ToArray(),
            session.DungeonRunId,
            session.DungeonSeed,
            session.TerminationReason,
            session.CreatedAt,
            session.StartedAt,
            session.LastActiveAt,
            session.EndedAt,
            alreadyExists,
            session.DungeonLevel
        );
}

public sealed record SessionHero(
    Guid Id,
    string Name,
    string ClassCode,
    int Level,
    int DungeonLevel = 1
)
{
    public static SessionHero From(Hero hero) =>
        new(hero.Id, hero.Name, hero.ClassCode, hero.Level, hero.DungeonLevel);
}
