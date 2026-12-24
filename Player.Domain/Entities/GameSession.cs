using Player.Domain.Enums;

namespace Player.Domain.Entities;

public sealed class GameSession
{
    public Guid Id { get; set; }

    /// <summary>Most heroes a party can hold (ADR-GLOB-012).</summary>
    public const int MaxMembers = 4;

    /// <summary>Player who opened the lobby. Never changes: history, not authority.</summary>
    public Guid CreatorPlayerId { get; set; }

    /// <summary>
    /// Player who starts, kicks and abandons (ADR-GLOB-012). Starts as the creator, then follows
    /// a hand-over or the departure of the owner.
    /// </summary>
    public Guid OwnerPlayerId { get; set; }

    /// <summary>Code a friend types to join the lobby; null for sessions created before parties.</summary>
    public string? InviteCode { get; set; }
    public Guid? MatchmakingGroupId { get; set; }
    public GameSessionStatus Status { get; set; }
    public string Mode { get; set; } = string.Empty;
    public Guid? DungeonRunId { get; set; }
    public int? DungeonLevel { get; set; }
    public string? DungeonSeed { get; set; }

    /// <summary>Session-wide order of transitions, including those without an outbox event.</summary>
    public long TransitionSequence { get; set; }
    public bool ProgressionRecorded { get; set; }

    /// <summary>Why the session ended. Null until it reaches a terminal state.</summary>
    public string? TerminationReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? LastActiveAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public MatchmakingGroup? MatchmakingGroup { get; set; }
    public ICollection<GameSessionMember> Members { get; set; } = new List<GameSessionMember>();
    public ICollection<GameSessionTransition> Transitions { get; set; } =
        new List<GameSessionTransition>();
}
