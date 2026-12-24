using System.Text.Json;
using FluentAssertions;
using Leaderboard.Contracts.Collection.V1;
using Player.Application.Statistics;
using Player.Domain.Entities;

namespace Player.Test.Features;

internal static class ContextEvents
{
    internal static JsonElement Read(OutboxMessage message, string code, Guid correlationId)
    {
        string type = code switch
        {
            "P08" => "player.lobby-closed",
            "P11" => "player.matchmaking-entry-resolved",
            "P15" => "player.lobby-hero-changed",
            _ => throw new ArgumentOutOfRangeException(nameof(code)),
        };
        var envelope = GameEventEnvelope.Parser.ParseFrom(message.Body);
        message.RoutingKey.Should().Be($"{type}.v1");
        envelope.EventType.Should().Be(type);
        envelope.MessageId.Should().Be(message.MessageId.ToString("D"));
        envelope.TransactionId.Should().Be(message.TransactionId.ToString("D"));
        envelope.ProducerSquad.Should().Be(ProducerSquad.Player);
        envelope.CorrelationId.Should().Be(correlationId.ToString("D"));
        // The serialized body keeps .NET ticks. PostgreSQL stores the indexed time in microseconds.
        (envelope.OccurredAt.ToDateTimeOffset().UtcTicks / TimeSpan.TicksPerMicrosecond)
            .Should()
            .Be(message.OccurredAt.UtcTicks / TimeSpan.TicksPerMicrosecond);
        envelope.EventVersion.Should().Be(1);
        envelope.EnvelopeVersion.Should().Be(1);
        envelope.ContextRecord.Should().BeNull();
        GameEventContract.Validate(envelope).Should().BeEmpty();
        var record = JsonSerializer.Deserialize<JsonElement>(
            CollectionRecords.WriteContext(envelope.TypedContext)
        );
        record.GetProperty("event").GetString().Should().Be(code);
        return record;
    }
}
