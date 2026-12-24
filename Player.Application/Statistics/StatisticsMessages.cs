using System.Security.Cryptography;
using System.Text;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Leaderboard.Contracts.Collection.V1;
using Player.Domain.Entities;

namespace Player.Application.Statistics;

public static partial class StatisticsMessages
{
    // One identity per fact across retries and historical imports, independent of delivery time.
    private static Guid StableId(string key) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes(key)).AsSpan(0, 16));

    public static OutboxMessage Created(Hero hero, int? initialDungeonLevel)
    {
        string code = hero.ClassCode.ToLowerInvariant();
        var envelope = Header("player.hero-created", hero.Id, hero.Id, hero.CreatedAt);
        envelope.HeroCreated = new HeroCreated
        {
            Actor = new Actor
            {
                HeroId = hero.Id.ToString("D"),
                PlayerId = hero.PlayerId.ToString("D"),
            },
            // Player identifies classes by code. Keep the legacy UUID stable across players.
            HeroClassId = StableId($"player.hero-class:{code}").ToString("D"),
        };
        var fields = new HeroCreatedFields { ClassCode = code };
        if (initialDungeonLevel is { } level)
            fields.InitialDungeonLevel = checked((uint)level);
        envelope.HeroCreated.MergeFrom(fields.ToByteArray());
        IReadOnlyList<string> errors = GameEventContract.Validate(envelope);
        if (errors.Count != 0)
            throw new InvalidOperationException(string.Join(" ", errors));
        return Serialize(envelope);
    }

    public static OutboxMessage Baseline(Hero hero, DateTimeOffset observedAt) =>
        Record(
            hero.Id,
            hero.PlayerId,
            null,
            null,
            hero.DungeonLevel,
            hero.DungeonLevel,
            false,
            "baseline",
            observedAt
        );

    public static OutboxMessage Progress(
        Guid sessionId,
        GameSessionMember member,
        int before,
        bool eligible,
        string reason,
        DateTimeOffset occurredAt
    ) =>
        Record(
            member.HeroId,
            member.Hero.PlayerId,
            sessionId,
            member.DungeonRunId!.Value,
            before,
            member.DungeonLevelAfter!.Value,
            eligible,
            reason,
            occurredAt
        );

    private static OutboxMessage Record(
        Guid heroId,
        Guid playerId,
        Guid? sessionId,
        Guid? runId,
        int before,
        int after,
        bool eligible,
        string reason,
        DateTimeOffset occurredAt
    )
    {
        if (heroId == Guid.Empty || playerId == Guid.Empty || before < 1 || after < 1)
            throw new InvalidOperationException(
                "Dungeon progress requires a hero, owner and positive levels."
            );

        var progress = new DungeonProgressRecorded
        {
            HeroId = heroId.ToString("D"),
            PlayerId = playerId.ToString("D"),
            DungeonLevelBefore = (uint)before,
            DungeonLevelAfter = (uint)after,
            Eligible = eligible,
            Reason = reason,
        };
        if (runId.HasValue && sessionId.HasValue)
        {
            progress.RunId = runId.Value.ToString("D");
            progress.GameSessionId = sessionId.Value.ToString("D");
        }

        var messageId = StableId($"player.dungeon-progress:{heroId:D}:{runId:D}");
        var envelope = Header(
            "player.dungeon-progress-recorded",
            messageId,
            runId ?? heroId,
            occurredAt
        );
        if (sessionId.HasValue)
            envelope.CorrelationId = sessionId.Value.ToString("D");
        // Leaderboard.Contracts 4 preserves the new oneof field as unknown bytes.
        envelope.MergeFrom(
            new ProgressEnvelope { DungeonProgressRecorded = progress }.ToByteArray()
        );
        return Serialize(envelope);
    }

    private static GameEventEnvelope Header(
        string eventType,
        Guid messageId,
        Guid transactionId,
        DateTimeOffset occurredAt
    ) =>
        new()
        {
            EnvelopeVersion = 1,
            MessageId = messageId.ToString("D"),
            TransactionId = transactionId.ToString("D"),
            ProducerSquad = ProducerSquad.Player,
            EventType = eventType,
            EventVersion = 1,
            OccurredAt = Timestamp.FromDateTimeOffset(occurredAt),
        };

    private static OutboxMessage Serialize(GameEventEnvelope envelope) =>
        new()
        {
            MessageId = Guid.Parse(envelope.MessageId),
            TransactionId = Guid.Parse(envelope.TransactionId),
            RoutingKey = $"{envelope.EventType}.v{envelope.EventVersion}",
            OccurredAt = envelope.OccurredAt.ToDateTimeOffset(),
            Body = envelope.ToByteArray(),
        };
}
