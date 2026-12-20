namespace Player.Domain.Entities;

/// <summary>States of a <see cref="MatchmakingQueueEntry"/>, persisted by name.</summary>
public static class MatchmakingQueueStatus
{
    public const string Waiting = "Waiting";
    public const string Matched = "Matched";
    public const string Cancelled = "Cancelled";
    public const string Expired = "Expired";
}
