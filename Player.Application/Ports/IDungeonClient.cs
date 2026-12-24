namespace Player.Application.Ports;

/// <summary>Starts the Dungeon-owned run associated with a Player game session.</summary>
public interface IDungeonClient
{
    Task<DungeonRun> StartRunAsync(DungeonRunStart start, CancellationToken cancellationToken);
}

public interface IDungeonRunAbandoner
{
    Task<bool> AbandonRunAsync(Guid sessionId, Guid runId, CancellationToken cancellationToken);

    /// <summary>Takes a member's heroes out of a run that goes on. False when it has ended.</summary>
    /// <exception cref="Domain.Exceptions.ConflictException">A fight is unresolved.</exception>
    Task<DungeonDeparture> LeaveRunAsync(
        Guid sessionId,
        Guid runId,
        Guid playerId,
        CancellationToken cancellationToken
    );
}

public readonly record struct DungeonDeparture(bool Left, DateTimeOffset? EffectiveAt);

public sealed record DungeonRunStart(
    Guid CommandId,
    Guid SessionId,
    Guid RequestedByPlayerId,
    Guid CreatorPlayerId,
    IReadOnlyList<DungeonParticipant> Participants,
    int DungeonLevel,
    string? Seed,
    IReadOnlyList<DungeonHeroSnapshot>? Roster = null,
    Guid? MatchmakingGroupId = null
);

public sealed record DungeonHeroSnapshot(
    Guid HeroId,
    string ClassCode,
    int DungeonLevel,
    int HeroLevel
);

public sealed record DungeonRun(Guid Id, string Seed, int DungeonLevel = 1);

public sealed record DungeonParticipant(Guid HeroId, Guid PlayerId);
