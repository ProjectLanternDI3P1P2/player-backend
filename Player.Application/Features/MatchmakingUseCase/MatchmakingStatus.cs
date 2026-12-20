using Player.Domain.Entities;

namespace Player.Application.Features.MatchmakingUseCase;

/// <summary>Whether a player is searching, and since when. Nothing else is shared before a match.</summary>
public sealed record MatchmakingStatus(
    bool Searching,
    Guid? HeroId = null,
    DateTimeOffset? SearchingSince = null
)
{
    public static MatchmakingStatus Idle { get; } = new(false);

    public static MatchmakingStatus From(MatchmakingQueueEntry? entry) =>
        entry is null ? Idle : new(true, entry.HeroId, entry.EnteredAt);
}

/// <summary>A group the matchmaker formed: the lobby and the players to tell.</summary>
public sealed record FormedMatch(Guid SessionId, IReadOnlyList<Guid> PlayerIds);
