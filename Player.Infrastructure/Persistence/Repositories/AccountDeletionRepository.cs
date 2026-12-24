using Microsoft.EntityFrameworkCore;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Repositories;
using PlayerEntity = Player.Domain.Entities.Player;

namespace Player.Infrastructure.Persistence.Repositories;

public sealed class AccountDeletionRepository(PlayerDbContext db) : IAccountDeletionRepository
{
    public async Task<PlayerEntity> LockOrCreateAsync(
        string subject,
        DateTimeOffset now,
        CancellationToken token
    )
    {
        string marker = DeletedAccount.SubjectMarker(subject);
        var player = await LockIdentityAsync(subject, marker, token);
        if (player is not null)
            return player;

        // A newly registered identity may not have called Player yet. Use the same ID as
        // lazy provisioning, so concurrent requests serialize on the same unique key.
        Guid id = Guid.Parse(subject);
        string handle = id.ToString("N");
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO player (id, external_user_id, display_name, public_handle, account_status,
                                new_game_plus_level, created_at)
            VALUES ({id}, {subject}, {DeletedAccount.AnonymousPlayerName}, {handle}, 'Active', 0, {now})
            ON CONFLICT DO NOTHING
            """,
            token
        );
        return await LockIdentityAsync(subject, marker, token)
            ?? throw new InvalidOperationException("Could not reserve the account identity.");
    }

    public Task<PlayerEntity?> LockPendingAsync(string subject, CancellationToken token) =>
        db
            .Players.FromSql(
                $"""
                SELECT * FROM player WHERE external_user_id = {subject}
                  AND account_status = {DeletedAccount.Status} AND anonymized_at IS NOT NULL
                FOR UPDATE
                """
            )
            .SingleOrDefaultAsync(token);

    // Serialize account/hero writes and starts, while allowing a worker that
    // already owns the queue row to finish its foreign-key checks. Deletion
    // locks that row before checking whether the worker created an open lobby.
    private Task<PlayerEntity?> LockIdentityAsync(
        string subject,
        string marker,
        CancellationToken token
    ) =>
        db
            .Players.FromSql(
                $"SELECT * FROM player WHERE external_user_id IN ({subject}, {marker}) FOR NO KEY UPDATE"
            )
            .SingleOrDefaultAsync(token);

    public async Task<IReadOnlyList<Hero>> LockHeroesAsync(
        Guid playerId,
        CancellationToken token
    ) =>
        await db
            .Heroes.FromSql(
                $"SELECT * FROM hero WHERE player_id = {playerId} ORDER BY id FOR NO KEY UPDATE"
            )
            .ToListAsync(token);

    public Task<bool> HasOpenSessionAsync(Guid playerId, CancellationToken token) =>
        db.GameSessions.AnyAsync(
            session =>
                GameSessionStatusExtensions.OpenStatuses.Contains(session.Status)
                && (
                    session.CreatorPlayerId == playerId
                    || session.Members.Any(member =>
                        member.Hero.PlayerId == playerId
                        && member.MemberStatus == GameSessionMemberStatus.Active
                    )
                ),
            token
        );

    public async Task ClearTransientDataAsync(Guid playerId, CancellationToken token)
    {
        await db.IdempotencyKeys.Where(key => key.PlayerId == playerId).ExecuteDeleteAsync(token);
        await db
            .MatchmakingQueueEntries.Where(entry => entry.PlayerId == playerId)
            .ExecuteDeleteAsync(token);
    }
}
