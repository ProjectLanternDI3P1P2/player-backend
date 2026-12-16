using Player.Domain.Enums;

namespace Player.Domain.Entities;

public sealed class GameSession
{
    public Guid Id { get; set; }
    public Guid CreatorPlayerId { get; set; }
    public Guid? MatchmakingGroupId { get; set; }
    public GameSessionStatus Status { get; set; }
    public string Mode { get; set; } = string.Empty;
    public Guid? DungeonRunId { get; set; }
    public int? DungeonLevel { get; set; }
    public string? DungeonSeed { get; set; }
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
