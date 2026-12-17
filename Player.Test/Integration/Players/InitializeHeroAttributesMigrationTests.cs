using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Player.Domain.Entities;
using Player.Infrastructure.Persistence;
using Player.Infrastructure.Persistence.Seeding;

namespace Player.Test.Integration.Players;

public sealed class InitializeHeroAttributesMigrationTests
{
    [Fact]
    public async Task Up_RepairsOnlyKnownClassesWithAllFourAttributesAtZero()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var database = await TestDatabase.CreateAsync(
            $"player_test_attributes_{Guid.NewGuid():N}",
            "20261216081232_TrackSessionLifecycle"
        );
        await using var context = new PlayerDbContext(
            new DbContextOptionsBuilder<PlayerDbContext>()
                .UseNpgsql(database.ConnectionString)
                .Options
        );
        var player = new Player.Domain.Entities.Player
        {
            Id = Guid.NewGuid(),
            DisplayName = "Test",
        };
        context.Players.Add(player);
        context.HeroClasses.AddRange(PlayerFakeDataGenerator.CreateHeroClasses());
        context.HeroClasses.Add(new HeroClass { Code = "other", Label = "Other" });
        context.Heroes.AddRange(
            Hero("warrior", "Warrior"),
            Hero("mage", "Mage"),
            Hero("shaman", "Shaman"),
            Hero("other", "Other"),
            Hero("mage", "Custom", agility: 3)
        );
        await context.SaveChangesAsync(cancellationToken);
        context.ChangeTracker.Clear();

        await context.Database.MigrateAsync(
            "20261217103701_InitializeHeroAttributes",
            cancellationToken
        );

        var heroes = await context.Heroes.ToDictionaryAsync(h => h.Name, cancellationToken);
        heroes.Values.Should().OnlyContain(h => h.Level == 7 && h.DungeonLevel == 3);
        Attributes(heroes["Warrior"]).Should().Be((18, 16, 9, 7));
        Attributes(heroes["Mage"]).Should().Be((6, 9, 14, 20));
        Attributes(heroes["Shaman"]).Should().Be((8, 13, 12, 17));
        Attributes(heroes["Other"]).Should().Be((0, 0, 0, 0));
        Attributes(heroes["Custom"]).Should().Be((0, 0, 3, 0));

        Hero Hero(string code, string name, int agility = 0) =>
            new()
            {
                PlayerId = player.Id,
                ClassCode = code,
                Name = name,
                Level = 7,
                DungeonLevel = 3,
                Agility = agility,
            };
    }

    private static (int, int, int, int) Attributes(Hero hero) =>
        (hero.Strength, hero.Endurance, hero.Agility, hero.Intelligence);
}
