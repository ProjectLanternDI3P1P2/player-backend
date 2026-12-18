using Player.Domain.Entities;
using PlayerEntity = Player.Domain.Entities.Player;

namespace Player.Domain.Repositories;

public interface IAccountDeletionRepository
{
    Task<PlayerEntity> LockOrCreateAsync(
        string subject,
        DateTimeOffset now,
        CancellationToken token
    );
    Task<PlayerEntity?> LockPendingAsync(string subject, CancellationToken token);
    Task<IReadOnlyList<Hero>> LockHeroesAsync(Guid playerId, CancellationToken token);
    Task<bool> HasOpenSessionAsync(Guid playerId, CancellationToken token);
    Task ClearTransientDataAsync(Guid playerId, CancellationToken token);
}
