using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;

namespace Player.Application.Features.GameSessionUseCase;

internal static class LobbyAccess
{
    /// <summary>Locks the lobby, then checks the caller owns it or, for any member, is in it.</summary>
    public static async Task<GameSession> GetLobbyForUpdateAsync(
        IGameSessionRepository repository,
        Guid sessionId,
        Guid playerId,
        bool ownerOnly,
        string accessRejection,
        string stateRejection,
        CancellationToken cancellationToken
    )
    {
        GameSession? session = await repository.GetByIdForUpdateAsync(sessionId, cancellationToken);
        if (session is null)
            throw new KeyNotFoundException($"Session '{sessionId}' was not found.");
        bool allowed = ownerOnly
            ? session.OwnerPlayerId == playerId
            : LobbyRules.PresentMemberOf(session, playerId) is not null;
        if (!allowed)
            throw new ConflictException(accessRejection);
        if (session.Status != GameSessionStatus.Lobby)
            throw new ConflictException(stateRejection);
        return session;
    }
}
