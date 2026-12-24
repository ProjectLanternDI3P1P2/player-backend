using Player.Domain.Entities;

namespace Player.Domain.Repositories;

public interface IMatchmakingRepository
{
    Task<MatchmakingQueueEntry?> GetWaitingForPlayerAsync(
        Guid playerId,
        CancellationToken cancellationToken
    );

    /// <summary>Serialize cancellation with the transaction assigning a group or expiring a search.</summary>
    Task<MatchmakingQueueEntry?> LockWaitingForCancellationAsync(
        Guid playerId,
        CancellationToken cancellationToken
    );

    void AddOutboxMessage(OutboxMessage message);

    Task<int> GetNewGamePlusLevelAsync(Guid playerId, CancellationToken cancellationToken);

    /// <summary>
    /// Locks the whole queue for this transaction and returns who waits, with their heroes. Null
    /// when another instance is forming groups right now: skip this pass.
    /// </summary>
    Task<IReadOnlyList<MatchmakingQueueEntry>?> TryLockWaitingAsync(
        CancellationToken cancellationToken
    );

    void Add(MatchmakingQueueEntry entry);
    void AddGroup(MatchmakingGroup group);
}
