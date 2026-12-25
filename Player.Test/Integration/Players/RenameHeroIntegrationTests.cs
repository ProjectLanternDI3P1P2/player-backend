using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Player.Domain.Entities;
using Player.Infrastructure.Persistence;
using PlayerEntity = Player.Domain.Entities.Player;

namespace Player.Test.Integration.Players;

[Collection(PlayerEndpointCollection.Name)]
public sealed class RenameHeroIntegrationTests(PlayerEndpointFixture fixture)
{
    [Fact]
    public async Task Rename_Me_UpdatesTheRankingProfileWithoutPublishingANewGameEvent()
    {
        Guid playerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        await fixture.SeedAsync(context => SeedAsync(context, playerId, heroId));
        int before = 0;
        await fixture.AssertAsync(context => before = context.OutboxMessages.Count());
        var token = TestContext.Current.CancellationToken;
        using var client = fixture.HttpClient;
        using var rename = await client.PutAsJsonAsync(
            $"/api/player/v1/me/heroes/{heroId}/name",
            new { name = "  Maelle  " },
            token
        );
        rename.StatusCode.Should().Be(HttpStatusCode.NoContent);

        using var ranking = await client.PostAsJsonAsync(
            "/internal/hero-ranking-profiles",
            new[] { heroId },
            token
        );
        ranking.EnsureSuccessStatusCode();
        var profiles = await ranking.Content.ReadFromJsonAsync<HeroRankingProfile[]>(token);
        profiles
            .Should()
            .Equal(
                new HeroRankingProfile(
                    heroId,
                    "Maelle",
                    $"rename-test-{playerId:N}",
                    "test-player",
                    PlayerPublicHandle.Create("test-player", playerId)
                )
            );
        await fixture.AssertAsync(context => context.OutboxMessages.Count().Should().Be(before));
    }

    [Theory]
    [InlineData("  Maelle Dawn ", "Maelle Dawn")]
    [InlineData("ASTER", "ASTER")]
    [InlineData("Aster", "Aster")]
    [InlineData("Ghost", "Ghost")] // Only a deleted hero wears it.
    public async Task Rename_AvailableName_PersistsItTrimmed(string name, string expected)
    {
        Guid playerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        await fixture.SeedAsync(context => SeedAsync(context, playerId, heroId));

        HttpResponseMessage response = await RenameAsync(playerId, heroId, name);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await AssertNameAsync(heroId, expected);
    }

    [Theory]
    [InlineData("Brom")]
    [InlineData("bROM")]
    public async Task Rename_NameOfAnotherHero_IsRejectedLikeACreation(string name)
    {
        Guid playerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        await fixture.SeedAsync(context => SeedAsync(context, playerId, heroId));

        HttpResponseMessage response = await RenameAsync(playerId, heroId, name);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement problem = await ReadJsonAsync(response);
        problem
            .GetProperty("detail")
            .GetString()
            .Should()
            .Be("A hero with this name already exists for this player.");
        await AssertNameAsync(heroId, "Aster");
    }

    [Theory]
    [InlineData("", "Hero name is required.")]
    [InlineData(
        "A1ex",
        "Hero name must contain 3 to 24 letters and may include spaces, hyphens, or apostrophes."
    )]
    public async Task Rename_InvalidName_ReportsTheNameField(string name, string message)
    {
        Guid playerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        await fixture.SeedAsync(context => SeedAsync(context, playerId, heroId));

        HttpResponseMessage response = await RenameAsync(playerId, heroId, name);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        JsonElement problem = await ReadJsonAsync(response);
        problem
            .GetProperty("errors")
            .GetProperty("name")
            .EnumerateArray()
            .Select(error => error.GetString())
            .Should()
            .Equal(message);
        await AssertNameAsync(heroId, "Aster");
    }

    [Fact]
    public async Task Rename_ForeignOrDeletedHero_ReturnsNotFound()
    {
        Guid playerId = Guid.NewGuid();
        Guid deletedHeroId = Guid.NewGuid();
        Guid otherPlayerId = Guid.NewGuid();
        Guid foreignHeroId = Guid.NewGuid();
        await fixture.SeedAsync(context =>
            SeedAsync(context, playerId, Guid.NewGuid(), deletedHeroId)
        );
        await fixture.SeedAsync(context => SeedAsync(context, otherPlayerId, foreignHeroId));
        fixture.AuthenticateAs(playerId);

        HttpResponseMessage foreign = await RenameAsync(playerId, foreignHeroId, "Celia");
        HttpResponseMessage deleted = await RenameAsync(playerId, deletedHeroId, "Celia");

        foreign.StatusCode.Should().Be(HttpStatusCode.NotFound);
        deleted.StatusCode.Should().Be(HttpStatusCode.NotFound);
        await AssertNameAsync(foreignHeroId, "Aster");
        await AssertNameAsync(deletedHeroId, "Ghost");
    }

    private Task<HttpResponseMessage> RenameAsync(Guid playerId, Guid heroId, string name) =>
        fixture.HttpClient.PutAsJsonAsync(
            $"/api/player/v1/{playerId}/heroes/{heroId}/name",
            new { name },
            TestContext.Current.CancellationToken
        );

    private static Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

    private Task AssertNameAsync(Guid heroId, string expected) =>
        fixture.AssertAsync(context =>
            context.Heroes.Single(hero => hero.Id == heroId).Name.Should().Be(expected)
        );

    private static Task SeedAsync(
        PlayerDbContext context,
        Guid playerId,
        Guid heroId,
        Guid? deletedHeroId = null
    )
    {
        string classCode = $"rename-test-{playerId:N}";
        Hero CreateHero(Guid id, string name, bool isDeleted = false) =>
            new()
            {
                Id = id,
                PlayerId = playerId,
                ClassCode = classCode,
                Name = name,
                IsDeleted = isDeleted,
                CreatedAt = DateTimeOffset.UtcNow,
            };
        context.AddRange(
            new PlayerEntity
            {
                Id = playerId,
                DisplayName = "test-player",
                PublicHandle = PlayerPublicHandle.Create("test-player", playerId),
                AccountStatus = "Active",
                CreatedAt = DateTimeOffset.UtcNow,
            },
            new HeroClass
            {
                Code = classCode,
                Label = "Rename test",
                BaseHealth = 1,
            },
            CreateHero(heroId, "Aster"),
            CreateHero(Guid.NewGuid(), "Brom"),
            CreateHero(deletedHeroId ?? Guid.NewGuid(), "Ghost", isDeleted: true)
        );
        return Task.CompletedTask;
    }
}
