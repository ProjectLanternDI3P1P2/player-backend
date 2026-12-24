using Player.Domain.Entities;

namespace Player.Domain.Repositories;

public interface IGameSessionRepository
{
    Task<IdempotencyKey?> GetIdempotencyKeyAsync(Guid key, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<Guid, DateTimeOffset>?> GetRunDeparturesAsync(
        Guid sessionId,
        Guid runId,
        CancellationToken cancellationToken
    );
    Task<GameSession?> GetByIdAsync(Guid sessionId, CancellationToken cancellationToken);
    Task<GameSession?> GetLobbyForHeroAsync(Guid heroId, CancellationToken cancellationToken);
    Task<GameSession?> GetByIdForUpdateAsync(Guid sessionId, CancellationToken cancellationToken);
    Task<GameSession?> GetByInviteCodeForUpdateAsync(
        string inviteCode,
        CancellationToken cancellationToken
    );
    Task<Hero?> GetActiveHeroForUpdateAsync(
        Guid heroId,
        Guid playerId,
        CancellationToken cancellationToken
    );
    Task<IReadOnlyList<GameSession>> ListOpenSessionsForHeroForUpdateAsync(
        Guid heroId,
        CancellationToken cancellationToken
    );
    Task<Guid?> FindOpenSessionIdForHeroAsync(Guid heroId, CancellationToken cancellationToken);

    /// <summary>The hero is in the matchmaking queue: it cannot enter a lobby meanwhile.</summary>
    Task<bool> IsHeroSearchingAsync(Guid heroId, CancellationToken cancellationToken);
    void Add(GameSession session);
    void RemoveMember(GameSessionMember member);
    void AddMember(GameSessionMember member);
    void AddTransition(GameSessionTransition transition);
    void AddIdempotencyKey(IdempotencyKey idempotencyKey);
    void AddOutboxMessage(OutboxMessage message);
}
