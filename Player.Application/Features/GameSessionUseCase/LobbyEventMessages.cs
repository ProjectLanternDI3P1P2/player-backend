using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Leaderboard.Contracts.Collection.V1;
using Player.Application.Statistics;
using Player.Domain.Entities;

namespace Player.Application.Features.GameSessionUseCase;

/// <summary>Builds the lobby events Leaderboard collects, ready for the outbox.</summary>
internal static class LobbyEventMessages
{
    private const string JoinedEventType = "player.game-session-participant-joined";
    private const string LeftEventType = "player.game-session-participant-left";

    public static OutboxMessage Joined(
        GameSession session,
        GameSessionTransition transition,
        Guid playerId,
        Guid heroId,
        bool isCreator,
        Guid causationId
    ) =>
        Build(session, transition, causationId, JoinedEventType, envelope =>
            envelope.ParticipantJoined = new ParticipantJoined
            {
                GameSessionId = session.Id.ToString("D"),
                Actor = ActorOf(playerId, heroId),
                IsCreator = isCreator,
            }
        );

    public static OutboxMessage Left(
        GameSession session,
        GameSessionTransition transition,
        Guid playerId,
        Guid heroId,
        ParticipantLeaveReason reason,
        Guid causationId
    ) =>
        Build(session, transition, causationId, LeftEventType, envelope =>
            envelope.ParticipantLeft = new ParticipantLeft
            {
                GameSessionId = session.Id.ToString("D"),
                Actor = ActorOf(playerId, heroId),
                Reason = reason,
            }
        );

    private static Actor ActorOf(Guid playerId, Guid heroId) =>
        new() { PlayerId = playerId.ToString("D"), HeroId = heroId.ToString("D") };

    private static OutboxMessage Build(
        GameSession session,
        GameSessionTransition transition,
        Guid causationId,
        string eventType,
        Action<GameEventEnvelope> setPayload
    )
    {
        Guid messageId = Guid.NewGuid();
        var envelope = new GameEventEnvelope
        {
            EnvelopeVersion = 1,
            MessageId = messageId.ToString("D"),
            TransactionId = transition.Id.ToString("D"),
            ProducerSquad = ProducerSquad.Player,
            EventType = eventType,
            EventVersion = 1,
            OccurredAt = Timestamp.FromDateTimeOffset(transition.OccurredAt),
            CorrelationId = session.Id.ToString("D"),
            CausationId = causationId.ToString("D"),
        };
        setPayload(envelope);
        if (envelope.ParticipantJoined is { } joined)
        {
            var fields = new ParticipantJoinedFields
            {
                TransitionSeq = (ulong)session.TransitionSequence,
                Origin = session.MatchmakingGroupId.HasValue ? "matchmaking" : "manual",
            };
            joined.MergeFrom(fields.ToByteArray());
        }
        else if (envelope.ParticipantLeft is { } left)
        {
            var fields = new ParticipantLeftFields
            {
                TransitionSeq = (ulong)session.TransitionSequence,
                Phase = session.DungeonRunId.HasValue ? "run" : "lobby",
            };
            if (session.DungeonRunId is { } runId)
                fields.RunId = runId.ToString("D");
            left.MergeFrom(fields.ToByteArray());
        }
        IReadOnlyList<string> errors = GameEventContract.Validate(envelope);
        if (errors.Count != 0)
        {
            throw new InvalidOperationException(string.Join(" ", errors));
        }

        return new OutboxMessage
        {
            MessageId = messageId,
            TransactionId = transition.Id,
            RoutingKey = $"{envelope.EventType}.v{envelope.EventVersion}",
            OccurredAt = transition.OccurredAt,
            Body = envelope.ToByteArray(),
        };
    }
}
