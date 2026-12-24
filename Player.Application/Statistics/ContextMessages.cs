using System.Text.Json;
using System.Text.Json.Serialization;
using Google.Protobuf;
using Player.Domain.Entities;
using Player.Domain.Enums;

namespace Player.Application.Statistics;

public static partial class StatisticsMessages
{
    private static readonly JsonSerializerOptions ContextJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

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
        return Context(
            "player.lobby-closed",
            session.Id,
            transition.Id,
            session.Id,
            transition.OccurredAt,
            new
            {
                Event = "P08",
                GameSessionId = session.Id,
                ClosedAt = transition.OccurredAt.ToUniversalTime(),
                Outcome = outcome,
                RunId = outcome == "started" ? session.DungeonRunId : null,
                TransitionSeq = session.TransitionSequence,
                Participants = session
                    .Members.Where(member => member.IsPresent)
                    .OrderBy(member => member.HeroId)
                    .Select(member => new { member.Hero.PlayerId, member.HeroId }),
            }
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
            new
            {
                Event = "P15",
                GameSessionId = session.Id,
                PlayerId = playerId,
                PreviousHeroId = previousHeroId,
                HeroId = heroId,
                ChangedAt = transition.OccurredAt.ToUniversalTime(),
                TransitionSeq = session.TransitionSequence,
            }
        );

    public static OutboxMessage MatchmakingResolved(
        MatchmakingQueueEntry entry,
        GameSessionTransition? formed = null
    )
    {
        if (entry.LeftAt is not { } resolvedAt || resolvedAt < entry.EnteredAt)
            throw new InvalidOperationException("A queue resolution must follow entry.");

        string outcome = entry.Status switch
        {
            MatchmakingQueueStatus.Matched when formed is not null && entry.GroupId.HasValue =>
                "matched",
            MatchmakingQueueStatus.Expired => "expired",
            MatchmakingQueueStatus.Cancelled => "cancelled",
            _ => throw new InvalidOperationException("The queue decision is incomplete."),
        };
        return Context(
            "player.matchmaking-entry-resolved",
            entry.Id,
            formed?.Id ?? entry.Id,
            formed?.SessionId ?? entry.Id,
            resolvedAt,
            new
            {
                Event = "P11",
                QueueEntryId = entry.Id,
                entry.PlayerId,
                entry.HeroId,
                EnteredAt = entry.EnteredAt.ToUniversalTime(),
                ResolvedAt = resolvedAt.ToUniversalTime(),
                Outcome = outcome,
                entry.RankAtEntry,
                entry.GroupId,
                GameSessionId = formed?.SessionId,
            }
        );
    }

    private static OutboxMessage Context<T>(
        string eventType,
        Guid factId,
        Guid transactionId,
        Guid correlationId,
        DateTimeOffset at,
        T record
    )
    {
        var envelope = Header(eventType, StableId($"{eventType}:{factId:D}"), transactionId, at);
        envelope.CorrelationId = correlationId.ToString("D");
        var extension = new ContextEnvelope
        {
            ContextRecord = new ContextRecord
            {
                RecordJson = JsonSerializer.Serialize(record, ContextJson),
            },
        };
        envelope.MergeFrom(extension.ToByteArray());
        return Serialize(envelope);
    }
}
