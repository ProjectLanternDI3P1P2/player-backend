using FluentAssertions;
using Google.Protobuf;
using Leaderboard.Contracts.Collection.V1;
using Microsoft.Extensions.DependencyInjection;
using Player.Application.Statistics;
using Player.Domain.Entities;
using Player.Infrastructure.Persistence;

namespace Player.Test.Integration.Players;

public sealed class StatisticsBackfillTests(PlayerEndpointFixture fixture)
    : IClassFixture<PlayerEndpointFixture>
{
    [Fact]
    public async Task RepeatedImports_OnlyUseKnownDatesAndDoNotInventRunProgress()
    {
        var player = new Player.Domain.Entities.Player
        {
            Id = Guid.NewGuid(),
            DisplayName = "Private player",
            AccountStatus = "Active",
        };
        var heroClass = new HeroClass { Code = "mage", Label = "Mage" };
        Hero Historical(string name) =>
            new()
            {
                Id = Guid.NewGuid(),
                PlayerId = player.Id,
                HeroClass = heroClass,
                ClassCode = "mage",
                Name = name,
                Level = 9,
                DungeonLevel = 4,
                CreatedAt = new DateTimeOffset(2025, 1, 21, 12, 0, 0, TimeSpan.Zero),
            };
        Hero dated = Historical("First");
        Hero undated = Historical("Second");
        undated.CreatedAt = default;
        Hero deleted = Historical("Third");
        deleted.IsDeleted = true;
        Hero recent = Historical("Fourth");
        await fixture.SeedAsync(db =>
        {
            db.Players.Add(player);
            db.Heroes.AddRange(dated, undated, deleted, recent);
            db.OutboxMessages.Add(StatisticsMessages.Created(recent, 1));
            return Task.CompletedTask;
        });

        Task<int> Import() =>
            fixture.InScopeAsync(services =>
                StatisticsBackfill.RunAsync(
                    services.GetRequiredService<PlayerDbContext>(),
                    TestContext.Current.CancellationToken
                )
            );

        (await Import()).Should().Be(3);
        (await Import()).Should().Be(0);
        await fixture.AssertAsync(db =>
        {
            var messages = db.OutboxMessages.ToList();
            messages.Should().HaveCount(4);
            var creation = GameEventEnvelope.Parser.ParseFrom(
                messages.Single(m => m.MessageId == dated.Id).Body
            );
            creation.OccurredAt.ToDateTimeOffset().Should().Be(dated.CreatedAt);
            var fields = HeroCreatedFields.Parser.ParseFrom(creation.HeroCreated.ToByteArray());
            fields.HasInitialDungeonLevel.Should().BeFalse();
            var baselines = messages
                .Where(m => m.RoutingKey == "player.dungeon-progress-recorded.v1")
                .Select(m => ProgressEnvelope.Parser.ParseFrom(m.Body).DungeonProgressRecorded)
                .ToArray();
            baselines
                .Select(b => b.HeroId)
                .Should()
                .BeEquivalentTo([dated.Id.ToString(), undated.Id.ToString()]);
            baselines
                .Should()
                .OnlyContain(b =>
                    b.Reason == "baseline"
                    && !b.HasRunId
                    && !b.HasGameSessionId
                    && b.HasEligible
                    && !b.Eligible
                    && b.DungeonLevelBefore == 4
                    && b.DungeonLevelAfter == 4
                );
        });
    }
}
