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

    public Task<MatchmakingQueueEntry?> LockWaitingForCancellationAsync(
        Guid playerId,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .MatchmakingQueueEntries.FromSql(
                $"SELECT * FROM matchmaking_queue_entry WHERE player_id={playerId} AND status={MatchmakingQueueStatus.Waiting} FOR UPDATE"
            )
            .SingleOrDefaultAsync(cancellationToken);

    public void AddOutboxMessage(OutboxMessage message) => dbContext.OutboxMessages.Add(message);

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

        // The advisory lock only serializes workers. Lock the tickets too so
        // concurrent cancellations cannot publish a contradictory resolution.
        return await dbContext
            .MatchmakingQueueEntries.FromSql(
                $"SELECT * FROM matchmaking_queue_entry WHERE status={MatchmakingQueueStatus.Waiting} ORDER BY entered_at,id FOR UPDATE"
            )
            .Include(entry => entry.Hero)
            .Include(entry => entry.Player)
            .OrderBy(entry => entry.EnteredAt)
            .ThenBy(entry => entry.Id)
            .ToListAsync(cancellationToken);
    }

    public void Add(MatchmakingQueueEntry entry) => dbContext.MatchmakingQueueEntries.Add(entry);

    public void AddGroup(MatchmakingGroup group) => dbContext.MatchmakingGroups.Add(group);
}
