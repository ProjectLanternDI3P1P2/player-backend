using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Player.Contracts.V1;
using Player.Domain.Entities;
using Player.Infrastructure.Persistence;
using PlayerEntity = Player.Domain.Entities.Player;

namespace Player.Test.Integration.Players;

[Collection(PlayerEndpointCollection.Name)]
public sealed class GetHeroSheetIntegrationTests(PlayerEndpointFixture fixture)
{
    [Fact]
    public async Task Allocate_UsesOnlyTheOwnedBudgetAndResetsWithoutRewritingBaseStats()
    {
        Guid playerId = Guid.NewGuid(),
            heroId = Guid.NewGuid();
        var token = TestContext.Current.CancellationToken;
        await fixture.SeedAsync(context => SeedAsync(context, playerId, heroId));
        string path = $"/api/player/v1/me/heroes/{heroId}";
        using var http = fixture.HttpClient;
        var allocation = new
        {
            strength = 2,
            agility = 1,
            intelligence = 1,
            endurance = 2,
        };
        foreach (int strength in new[] { -1, 7, int.MaxValue })
        {
            using var refused = await http.PutAsJsonAsync(
                path + "/attributes",
                allocation with
                {
                    strength = strength,
                },
                token
            );
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
        for (int i = 0; i < 2; i++)
        {
            using var saved = await http.PutAsJsonAsync(path + "/attributes", allocation, token);
            saved.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }
        var result = await http.GetFromJsonAsync<HeroSheetResponse>(path, token);
        result!.Attributes.Should().Be(new AttributesResponse(12, 5, 5, 3));
        result.MaximumHealth.Should().Be(113);
        result.MaximumMana.Should().Be(11);
        using var channel = fixture.CreateGrpcChannel();
        var snapshot = await new PlayerHeroService.PlayerHeroServiceClient(
            channel
        ).GetCombatantSnapshotAsync(
            new GetCombatantSnapshotRequest { HeroId = heroId.ToString() },
            cancellationToken: token
        );
        snapshot.Strength.Should().Be(14);
        snapshot.MaxHp.Should().Be(result.MaximumHealth);
        using var reset = await http.PutAsJsonAsync(
            path + "/attributes",
            new
            {
                strength = 0,
                agility = 0,
                intelligence = 0,
                endurance = 0,
            },
            token
        );
        reset.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await http.GetFromJsonAsync<HeroSheetResponse>(path, token))!
            .Attributes.Should()
            .Be(new AttributesResponse(10, 3, 4, 2));
        fixture.AuthenticateAs(Guid.NewGuid());
        using var other = await fixture.HttpClient.PutAsJsonAsync(
            path + "/attributes",
            allocation,
            token
        );
        other.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetSheet_WhenHeroIsOwned_ReturnsOnlyThePlayerOwnedSheet()
    {
        Guid playerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        await fixture.SeedAsync(context => SeedAsync(context, playerId, heroId));

        HttpResponseMessage response = await fixture.HttpClient.GetAsync(
            $"/api/player/v1/{playerId}/heroes/{heroId}",
            TestContext.Current.CancellationToken
        );

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        HeroSheetResponse? body = await response.Content.ReadFromJsonAsync<HeroSheetResponse>(
            TestContext.Current.CancellationToken
        );
        body.Should()
            .BeEquivalentTo(
                new HeroSheetResponse(
                    heroId,
                    "Aldric",
                    ClassCode(heroId),
                    4,
                    new DateTimeOffset(2026, 9, 29, 12, 0, 0, TimeSpan.Zero),
                    new AttributesResponse(10, 3, 4, 2),
                    101,
                    8,
                    13,
                    5,
                    [new AbilityResponse(SkillCode(heroId), "Strike", "SingleEnemy")]
                )
            );

        // The sheet shows the stats the hero fights with.
        using var channel = fixture.CreateGrpcChannel();
        CombatantSnapshotReply snapshot = await new PlayerHeroService.PlayerHeroServiceClient(
            channel
        ).GetCombatantSnapshotAsync(
            new GetCombatantSnapshotRequest { HeroId = heroId.ToString() },
            cancellationToken: TestContext.Current.CancellationToken
        );
        new[] { snapshot.MaxHp, snapshot.MaxMana, snapshot.Attack, snapshot.Speed }
            .Should()
            .Equal(body!.MaximumHealth, body.MaximumMana, body.Attack, body.Speed);
    }

    [Fact]
    public async Task GetSheet_WhenHeroBelongsToAnotherPlayer_ReturnsNotFound()
    {
        Guid ownerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        await fixture.SeedAsync(context => SeedAsync(context, ownerId, heroId));
        fixture.AuthenticateAs(Guid.NewGuid());

        HttpResponseMessage response = await fixture.HttpClient.GetAsync(
            $"/api/player/v1/{Guid.NewGuid()}/heroes/{heroId}",
            TestContext.Current.CancellationToken
        );

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static Task SeedAsync(PlayerDbContext context, Guid playerId, Guid heroId)
    {
        DateTimeOffset now = new(2026, 9, 29, 12, 0, 0, TimeSpan.Zero);
        var heroClass = new HeroClass
        {
            Code = ClassCode(heroId),
            Label = "Warrior",
            BaseHealth = 60,
        };
        var skill = new Skill
        {
            Code = SkillCode(heroId),
            ClassCode = heroClass.Code,
            Label = "Strike",
            RequiredLevel = 1,
            TargetingType = "SingleEnemy",
        };
        var hero = new Hero
        {
            Id = heroId,
            PlayerId = playerId,
            ClassCode = heroClass.Code,
            Name = "Aldric",
            Level = 4,
            Strength = 10,
            Endurance = 3,
            Agility = 4,
            Intelligence = 2,
            CreatedAt = now,
        };
        var heroSkill = new HeroSkill
        {
            HeroId = heroId,
            SkillCode = skill.Code,
            UnlockedAt = now,
            IsActive = true,
        };

        context.AddRange(
            new PlayerEntity
            {
                Id = playerId,
                DisplayName = "test-player",
                AccountStatus = "Active",
                CreatedAt = now,
            },
            heroClass,
            skill,
            hero,
            heroSkill
        );
        return Task.CompletedTask;
    }

    private sealed record HeroSheetResponse(
        Guid Id,
        string Name,
        string ClassCode,
        int Level,
        DateTimeOffset CreatedAt,
        AttributesResponse Attributes,
        int MaximumHealth,
        int MaximumMana,
        int Attack,
        int Speed,
        IReadOnlyList<AbilityResponse> Abilities
    );

    private sealed record AttributesResponse(
        int Strength,
        int Endurance,
        int Agility,
        int Intelligence
    );

    private sealed record AbilityResponse(string Code, string Label, string TargetingType);

    private static string ClassCode(Guid heroId) => $"warrior-{heroId:N}";

    private static string SkillCode(Guid heroId) => $"warrior-strike-{heroId:N}";
}
