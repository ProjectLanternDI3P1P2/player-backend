using Microsoft.EntityFrameworkCore;
using Player.Domain.Entities;
using Player.Domain.Repositories;

namespace Player.Infrastructure.Persistence.Repositories;

public sealed class MatchmakingRepository(PlayerDbContext dbContext) : IMatchmakingRepository
{
    // Any constant: it names the queue for pg_try_advisory_xact_lock.
    private const long QueueLockKey = 0x4C414E54_4D4D; // "LANT" "MM"

    public Task<MatchmakingQueueEntry?> GetWaitingForPlayerAsync(
        Guid playerId,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .MatchmakingQueueEntries.Include(entry => entry.Hero)
            .SingleOrDefaultAsync(
                entry =>
                    entry.PlayerId == playerId && entry.Status == MatchmakingQueueStatus.Waiting,
                cancellationToken
            );

    public Task<int> GetNewGamePlusLevelAsync(Guid playerId, CancellationToken cancellationToken) =>
        dbContext
            .Players.Where(player => player.Id == playerId)
            .Select(player => player.NewGamePlusLevel)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<MatchmakingQueueEntry>?> TryLockWaitingAsync(
        CancellationToken cancellationToken
    )
    {
        bool locked = await dbContext
            .Database.SqlQuery<bool>(
                $"SELECT pg_try_advisory_xact_lock({QueueLockKey}) AS \"Value\""
            )
            .SingleAsync(cancellationToken);
        if (!locked)
            return null;

        return await dbContext
            .MatchmakingQueueEntries.Include(entry => entry.Hero)
            .Include(entry => entry.Player)
            .Where(entry => entry.Status == MatchmakingQueueStatus.Waiting)
            .OrderBy(entry => entry.EnteredAt)
            .ToListAsync(cancellationToken);
    }

    public void Add(MatchmakingQueueEntry entry) => dbContext.MatchmakingQueueEntries.Add(entry);

    public void AddGroup(MatchmakingGroup group) => dbContext.MatchmakingGroups.Add(group);
}
