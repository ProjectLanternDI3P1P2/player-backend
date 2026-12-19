using Player.Domain.Enums;

namespace Player.Domain.Entities;

public sealed class GameSessionMember
{
    public Guid SessionId { get; set; }
    public Guid HeroId { get; set; }
    public GameSessionMemberStatus MemberStatus { get; set; }
    public DateTimeOffset JoinedAt { get; set; }

    /// <summary>The member is set to start; the owner starts without it.</summary>
    public bool IsReady { get; set; }
    public DateTimeOffset? LeftAt { get; set; }

    // These values are frozen for the heroes who actually started the run.
    public Guid? DungeonRunId { get; set; }
    public int? DungeonLevelAtStart { get; set; }
    public int? DungeonLevelAfter { get; set; }
    public bool IsPresent => MemberStatus == GameSessionMemberStatus.Active && LeftAt is null;

    public GameSession GameSession { get; set; } = null!;
    public Hero Hero { get; set; } = null!;
}
