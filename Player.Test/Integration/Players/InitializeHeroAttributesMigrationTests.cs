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
        await context.SaveChangesAsync(cancellationToken);
        await InsertHeroAsync("warrior", "Warrior");
        await InsertHeroAsync("mage", "Mage");
        await InsertHeroAsync("shaman", "Shaman");
        await InsertHeroAsync("other", "Other");
        await InsertHeroAsync("mage", "Custom", agility: 3);

        await context.Database.MigrateAsync(
            "20261217103701_InitializeHeroAttributes",
            cancellationToken
        );

        // Read only the columns of that time: the entity also maps the ones added since.
        var heroes = await context
            .Heroes.Select(h => new
            {
                h.Name,
                h.Level,
                h.DungeonLevel,
                Attributes = new[] { h.Strength, h.Endurance, h.Agility, h.Intelligence },
            })
            .ToDictionaryAsync(h => h.Name, cancellationToken);
        heroes.Values.Should().OnlyContain(h => h.Level == 7 && h.DungeonLevel == 3);
        heroes["Warrior"].Attributes.Should().Equal(18, 16, 9, 7);
        heroes["Mage"].Attributes.Should().Equal(6, 9, 14, 20);
        heroes["Shaman"].Attributes.Should().Equal(8, 13, 12, 17);
        heroes["Other"].Attributes.Should().Equal(0, 0, 0, 0);
        heroes["Custom"].Attributes.Should().Equal(0, 0, 3, 0);

        // In SQL because the entity maps columns that this older schema does not have yet.
        Task<int> InsertHeroAsync(string code, string name, int agility = 0) =>
            context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO hero (id, player_id, class_code, name, level, dungeon_level,
                    strength, endurance, agility, intelligence,
                    skin_tone, hair_style, hair_color, is_deleted, created_at)
                VALUES ({Guid.NewGuid()}, {player.Id}, {code}, {name}, 7, 3,
                    0, 0, {agility}, 0, 1, 'bob1', 1, false, now())
                """,
                cancellationToken
            );
    }
}
