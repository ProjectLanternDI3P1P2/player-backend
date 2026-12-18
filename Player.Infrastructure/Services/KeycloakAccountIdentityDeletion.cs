using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Player.Application.Features.PlayerUseCase.DeleteAccount;
using Player.Domain.Entities;
using Player.Domain.Repositories;
using Player.Infrastructure.Persistence;

namespace Player.Infrastructure.Services;

public sealed class KeycloakAccountDeletionOptions
{
    public string? BaseAddress { get; init; }
    public string Realm { get; init; } = "lantern";
    public string ClientId { get; init; } = "lantern-account-deletion";
    public string? ClientSecret { get; init; }
}

public sealed class KeycloakAccountIdentityDeletion(
    HttpClient client,
    IOptions<KeycloakAccountDeletionOptions> options,
    PlayerDbContext db,
    IAccountDeletionRepository accounts
) : IAccountIdentityDeletion
{
    public bool IsConfigured =>
        client.BaseAddress is not null && !string.IsNullOrWhiteSpace(options.Value.ClientSecret);

    public async Task CompleteAsync(string subject, CancellationToken token)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(token);
        var player = await accounts.LockPendingAsync(subject, token);
        if (player is null)
            return;

        string realm = Uri.EscapeDataString(options.Value.Realm);
        using var form = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = options.Value.ClientId,
                ["client_secret"] = options.Value.ClientSecret
                    ?? throw new InvalidOperationException("Keycloak client secret is missing."),
            }
        );
        using var auth = await client.PostAsync(
            $"realms/{realm}/protocol/openid-connect/token",
            form,
            token
        );
        auth.EnsureSuccessStatusCode();
        var credentials = await auth.Content.ReadFromJsonAsync<TokenResponse>(token);
        if (string.IsNullOrWhiteSpace(credentials?.AccessToken))
            throw new HttpRequestException("Keycloak returned no service access token.");

        using var request = new HttpRequestMessage(
            HttpMethod.Delete,
            $"admin/realms/{realm}/users/{Uri.EscapeDataString(subject)}"
        );
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            credentials.AccessToken
        );
        using var response = await client.SendAsync(request, token);
        if (response.StatusCode != HttpStatusCode.NotFound)
            response.EnsureSuccessStatusCode();

        player.ExternalUserId = DeletedAccount.SubjectMarker(subject);
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string AccessToken
    );
}
