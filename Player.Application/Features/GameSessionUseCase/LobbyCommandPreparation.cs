using Player.Domain.Entities;
using Player.Domain.Repositories;

namespace Player.Application.Features.GameSessionUseCase;

/// <summary>Who asks what of a lobby, and what to answer when it is refused.</summary>
internal sealed record LobbyCommandRequest(
    Guid CommandId,
    Guid PlayerId,
    Guid SessionId,
    string Scope,
    string Fingerprint,
    string AccessRejection,
    string StateRejection
);

internal sealed record LobbyCommandPreparation(
    GameSession? Lobby,
    GameSessionSnapshot? ExistingSnapshot
)
{
    public static async Task<LobbyCommandPreparation> CreateAsync(
        IGameSessionRepository repository,
        LobbyCommandRequest request,
        CancellationToken cancellationToken,
        bool ownerOnly = true
    )
    {
        IdempotencyKey? existing = await repository.GetIdempotencyKeyAsync(
            request.CommandId,
            cancellationToken
        );
        if (existing is not null)
            return new(
                null,
                await GameSessionIdempotency.GetExistingAsync(
                    repository,
                    existing,
                    request.PlayerId,
                    request.Scope,
                    request.Fingerprint,
                    cancellationToken
                )
            );

        GameSession lobby = await LobbyAccess.GetLobbyForUpdateAsync(
            repository,
            request.SessionId,
            request.PlayerId,
            ownerOnly,
            request.AccessRejection,
            request.StateRejection,
            cancellationToken
        );
        existing = await repository.GetIdempotencyKeyAsync(request.CommandId, cancellationToken);
        return existing is null
            ? new(lobby, null)
            : new(
                null,
                await GameSessionIdempotency.GetExistingAsync(
                    repository,
                    existing,
                    request.PlayerId,
                    request.Scope,
                    request.Fingerprint,
                    cancellationToken
                )
            );
    }
}
