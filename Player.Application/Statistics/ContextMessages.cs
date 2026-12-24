using Google.Protobuf.WellKnownTypes;
using Leaderboard.Contracts.Collection.V1;
using Player.Domain.Entities;
using Player.Domain.Enums;

namespace Player.Application.Statistics;

public static partial class StatisticsMessages
{
    // The party is the one still present at the decision, before terminal
    // transitions release its heroes. An empty lobby still has a closure.
    public static OutboxMessage LobbyClosed(GameSession session, GameSessionTransition transition)
    {
        string outcome = transition.TargetStatus switch
        {
            GameSessionStatus.Active when session.DungeonRunId.HasValue => "started",
            GameSessionStatus.Abandoned or GameSessionStatus.Failed => transition.Cause
            == "LobbyExpired"
                ? "expired"
                : "cancelled",
            _ => throw new InvalidOperationException(
                "A lobby needs a confirmed run or terminal decision."
            ),
        };
        var closed = new P08Record
        {
            GameSessionId = session.Id.ToString("D"),
            ClosedAt = Timestamp.FromDateTimeOffset(transition.OccurredAt),
            Outcome = outcome,
            TransitionSeq = checked((ulong)session.TransitionSequence),
        };
        if (outcome == "started")
            closed.RunId = session.DungeonRunId!.Value.ToString("D");
        closed.Participants.AddRange(
            session
                .Members.Where(member => member.IsPresent)
                .OrderBy(member => member.HeroId)
                .Select(member => new LobbyMember
                {
                    PlayerId = member.Hero.PlayerId.ToString("D"),
                    HeroId = member.HeroId.ToString("D"),
                })
        );
        return Context(
            "player.lobby-closed",
            session.Id,
            transition.Id,
            session.Id,
            transition.OccurredAt,
            new TypedContext { P08 = closed }
        );
    }

    public static OutboxMessage LobbyHeroChanged(
        GameSession session,
        GameSessionTransition transition,
        Guid playerId,
        Guid previousHeroId,
        Guid heroId
    ) =>
        Context(
            "player.lobby-hero-changed",
            transition.Id,
            transition.Id,
            session.Id,
            transition.OccurredAt,
            new TypedContext
            {
                P15 = new P15Record
                {
                    GameSessionId = session.Id.ToString("D"),
                    PlayerId = playerId.ToString("D"),
                    PreviousHeroId = previousHeroId.ToString("D"),
                    HeroId = heroId.ToString("D"),
                    ChangedAt = Timestamp.FromDateTimeOffset(transition.OccurredAt),
                    TransitionSeq = checked((ulong)session.TransitionSequence),
                },
            }
        );

    // Account deletion removes the queue row outright. Leave the tracked row
    // untouched so EF never attempts an update after the bulk delete.
    public static OutboxMessage CancelledBeforeErasure(
        MatchmakingQueueEntry waiting,
        DateTimeOffset resolvedAt
    ) =>
        waiting.Status == MatchmakingQueueStatus.Waiting
            ? QueueResolution(waiting, resolvedAt, "cancelled", null)
            : throw new InvalidOperationException("Only a pending search can be cancelled.");

    public static OutboxMessage MatchmakingResolved(
        MatchmakingQueueEntry entry,
        GameSessionTransition? formed = null
    )
    {
        string outcome = entry.Status switch
        {
            MatchmakingQueueStatus.Matched when formed is not null && entry.GroupId.HasValue =>
                "matched",
            MatchmakingQueueStatus.Expired => "expired",
            MatchmakingQueueStatus.Cancelled => "cancelled",
            _ => throw new InvalidOperationException("The queue decision is incomplete."),
        };
        return QueueResolution(entry, entry.LeftAt, outcome, formed);
    }

    private static OutboxMessage QueueResolution(
        MatchmakingQueueEntry entry,
        DateTimeOffset? leftAt,
        string outcome,
        GameSessionTransition? formed
    )
    {
        if (leftAt is not { } resolvedAt || resolvedAt < entry.EnteredAt)
            throw new InvalidOperationException("A queue resolution must follow entry.");
        var resolved = new P11Record
        {
            QueueEntryId = entry.Id.ToString("D"),
            PlayerId = entry.PlayerId.ToString("D"),
            HeroId = entry.HeroId.ToString("D"),
            EnteredAt = Timestamp.FromDateTimeOffset(entry.EnteredAt),
            ResolvedAt = Timestamp.FromDateTimeOffset(resolvedAt),
            Outcome = outcome,
            RankAtEntry = checked((uint)entry.RankAtEntry),
        };
        if (entry.RankKnown is { } known)
            resolved.RankKnown = known;
        if (formed is not null && entry.GroupId is { } group)
        {
            resolved.GameSessionId = formed.SessionId.ToString("D");
            resolved.GroupId = group.ToString("D");
        }
        return Context(
            "player.matchmaking-entry-resolved",
            entry.Id,
            formed?.Id ?? entry.Id,
            formed?.SessionId ?? entry.Id,
            resolvedAt,
            new TypedContext { P11 = resolved }
        );
    }

    private static OutboxMessage Context(
        string eventType,
        Guid factId,
        Guid transactionId,
        Guid correlationId,
        DateTimeOffset at,
        TypedContext record
    )
    {
        var envelope = Header(eventType, StableId($"{eventType}:{factId:D}"), transactionId, at);
        envelope.CorrelationId = correlationId.ToString("D");
        envelope.TypedContext = record;
        return Serialize(envelope);
    }
}
