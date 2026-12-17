using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Player.Domain.Entities;
using PlayerEntity = Player.Domain.Entities.Player;

namespace Player.Test.Integration.Players;

public sealed class HeroRankingProfilesIntegrationTests
{
    [Fact]
    public async Task InternalRead_ReturnsOnlyRequestedActiveHeroNamesAndClasses()
    {
        await using var fixture = new PlayerEndpointFixture();
        await fixture.InitializeAsync();
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        var player = new PlayerEntity
        {
            Id = Guid.NewGuid(),
            DisplayName = "Ranking player",
            AccountStatus = "Active",
        };
        var heroClass = new HeroClass { Code = "warrior", Label = "Warrior" };
        var active = new Hero
        {
            Id = Guid.NewGuid(),
            PlayerId = player.Id,
            HeroClass = heroClass,
            Name = "Aldric",
        };
        var deleted = new Hero
        {
            Id = Guid.NewGuid(),
            PlayerId = player.Id,
            HeroClass = heroClass,
            Name = "Brom",
            IsDeleted = true,
        };
        await fixture.SeedAsync(database =>
        {
            database.Players.Add(player);
            database.Heroes.AddRange(active, deleted);
            return Task.CompletedTask;
        });

        using HttpClient client = fixture.HttpClient;
        client.DefaultRequestHeaders.Remove("X-User-Id");
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            "/internal/hero-ranking-profiles",
            new[] { active.Id, active.Id, deleted.Id, Guid.NewGuid() },
            cancellationToken
        );

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        HeroRankingProfile[]? profiles =
            await response.Content.ReadFromJsonAsync<HeroRankingProfile[]>(cancellationToken);
        profiles
            .Should()
            .Equal(new HeroRankingProfile(active.Id, "Aldric", "warrior", "Ranking player"));

        using HttpResponseMessage invalid = await client.PostAsJsonAsync(
            "/internal/hero-ranking-profiles",
            new[] { Guid.Empty },
            cancellationToken
        );
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
