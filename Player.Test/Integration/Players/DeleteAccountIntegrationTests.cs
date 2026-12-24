using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Leaderboard.Contracts.Collection.V1;
using Microsoft.Extensions.DependencyInjection;
using Player.Application.Features.GameSessionUseCase;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Repositories;
using Player.Infrastructure.Persistence;

namespace Player.Test.Integration.Players;

[Collection(PlayerEndpointCollection.Name)]
public sealed class DeleteAccountIntegrationTests(PlayerEndpointFixture fixture)
{
    private const string AccountPath = "/api/player/v1/me/account";
    private const string Confirmed = AccountPath + "?confirm=true";

    [Fact]
    public async Task RebuildingAfterDeletion_OnlySeesAnAnonymousRankingIdentity()
    {
        var (playerId, heroId) = await fixture.SeedHeroAsync("rebuild");
        var token = TestContext.Current.CancellationToken;
        using var client = fixture.HttpClient;
        using var deletion = await client.DeleteAsync(Confirmed, token);
        deletion.StatusCode.Should().Be(HttpStatusCode.NoContent);

        client.DefaultRequestHeaders.Remove("X-User-Id");
        using var profile = await client.GetAsync(
            $"/api/player/v1/players/{playerId}/public-profile",
            token
        );
        profile.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var ranking = await client.PostAsJsonAsync(
            "/internal/hero-ranking-profiles",
            new[] { heroId, heroId },
            token
        );
        ranking.StatusCode.Should().Be(HttpStatusCode.OK);
        var rows = await ranking.Content.ReadFromJsonAsync<HeroRankingProfile[]>(token);
        var row = rows.Should().ContainSingle().Which;
        row.HeroId.Should().Be(heroId);
        row.Name.Should().Be(DeletedAccount.AnonymousHeroName);
        row.PlayerName.Should().BeNull();
        row.PublicHandle.Should().BeNull();
    }

    [Fact]
    public async Task ConfirmedDeletionIsIdempotentAndRevokesPlayerAccess()
    {
        var (otherId, _) = await fixture.SeedHeroAsync("other");
        var (playerId, heroId) = await fixture.SeedHeroAsync("account");
        var token = TestContext.Current.CancellationToken;
        using var client = fixture.HttpClient;

        using var first = await client.DeleteAsync(Confirmed, token);
        using var replay = await client.DeleteAsync(Confirmed, token);
        using var heroes = await client.GetAsync("/api/player/v1/me/heroes", token);
        first.StatusCode.Should().Be(HttpStatusCode.NoContent);
        replay.StatusCode.Should().Be(HttpStatusCode.NoContent);
        heroes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        await fixture.AssertAsync(db =>
        {
            var player = db.Players.Single(p => p.Id == playerId);
            player.DisplayName.Should().Be(DeletedAccount.AnonymousPlayerName);
            player.ExternalUserId.Should().Be(DeletedAccount.SubjectMarker(playerId.ToString("D")));
            db.Players.Single(p => p.Id == otherId).AnonymizedAt.Should().BeNull();
            db.Heroes.Single(h => h.Id == heroId)
                .Name.Should()
                .Be(DeletedAccount.AnonymousHeroName);
            var events = db
                .OutboxMessages.Where(m => m.RoutingKey == "player.account-deleted.v1")
                .AsEnumerable()
                .Select(m => GameEventEnvelope.Parser.ParseFrom(m.Body))
                .Where(e => e.PlayerAccountDeleted.PlayerId == playerId.ToString("D"));
            GameEventContract.Validate(events.Should().ContainSingle().Which).Should().BeEmpty();
        });
    }

    [Fact]
    public async Task MissingConfirmationAndOpenLobbyAreRejectedWithoutErasingThePlayer()
    {
        var (playerId, heroId) = await fixture.SeedHeroAsync("blocked");
        var lobby = await fixture.CreateLobbyAsync(playerId, heroId);
        var token = TestContext.Current.CancellationToken;
        using var client = fixture.HttpClient;

        using var unconfirmed = await client.DeleteAsync(AccountPath, token);
        using var openLobby = await client.DeleteAsync(Confirmed, token);
        unconfirmed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        openLobby.StatusCode.Should().Be(HttpStatusCode.Conflict);
        await fixture.AssertAsync(db =>
            db.Players.Single(p => p.Id == playerId).AnonymizedAt.Should().BeNull()
        );
        await fixture.InScopeAsync(async services =>
        {
            var repository = services.GetRequiredService<IGameSessionRepository>();
            var session = await repository.GetByIdAsync(lobby.SessionId, token);
            GameSessionTermination.Close(
                repository,
                session!,
                GameSessionStatus.Abandoned,
                "Test",
                "player",
                DateTimeOffset.UtcNow
            );
            return await services.GetRequiredService<PlayerDbContext>().SaveChangesAsync(token);
        });
        using var afterAbandon = await client.DeleteAsync(Confirmed, token);
        afterAbandon.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }
}
