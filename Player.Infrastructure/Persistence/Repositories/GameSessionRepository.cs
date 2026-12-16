using Microsoft.EntityFrameworkCore;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Repositories;

namespace Player.Infrastructure.Persistence.Repositories;

public sealed class GameSessionRepository(PlayerDbContext dbContext) : IGameSessionRepository
{
    public Task<IdempotencyKey?> GetIdempotencyKeyAsync(
        Guid key,
        CancellationToken cancellationToken
    ) => dbContext.IdempotencyKeys.SingleOrDefaultAsync(x => x.Key == key, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, DateTimeOffset>?> GetRunDeparturesAsync(
        Guid sessionId,
        Guid runId,
        CancellationToken cancellationToken
    )
    {
        // Closing a session sets LeftAt = EndedAt on everyone still present.
        // Query membership directly so a later hero deletion cannot erase a departure.
        var session = await dbContext
            .GameSessions.AsNoTracking()
            .Where(s => s.Id == sessionId && s.DungeonRunId == runId)
            .Select(s => new
            {
                Departures = s
                    .Members.Where(member =>
                        member.LeftAt != null && (s.EndedAt == null || member.LeftAt < s.EndedAt)
                    )
                    .Select(member => new { member.HeroId, member.LeftAt })
                    .ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);
        return session?.Departures.ToDictionary(
            member => member.HeroId,
            member => member.LeftAt!.Value
        );
    }

    public Task<GameSession?> GetByIdAsync(Guid sessionId, CancellationToken cancellationToken) =>
        dbContext
            .GameSessions.Include(x => x.Members)
                .ThenInclude(x => x.Hero)
            .SingleOrDefaultAsync(x => x.Id == sessionId, cancellationToken);

    public Task<GameSession?> GetByIdForUpdateAsync(
        Guid sessionId,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .GameSessions.FromSql($"SELECT * FROM game_session WHERE id = {sessionId} FOR UPDATE")
            .Include(x => x.Members)
                .ThenInclude(x => x.Hero)
            .SingleOrDefaultAsync(cancellationToken);

    public Task<Hero?> GetActiveHeroForUpdateAsync(
        Guid heroId,
        Guid playerId,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .Heroes.FromSql(
                $"SELECT * FROM hero WHERE id = {heroId} AND player_id = {playerId} AND NOT is_deleted FOR UPDATE"
            )
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<GameSession>> ListOpenSessionsForHeroForUpdateAsync(
        Guid heroId,
        CancellationToken cancellationToken
    )
    {
        string[] openStatuses = GameSessionStatusExtensions
            .OpenStatuses.Select(status => status.ToString())
            .ToArray();
        string activeMember = GameSessionMemberStatus.Active.ToString();
        return await dbContext
            .GameSessions.FromSql(
                $"""
                SELECT * FROM game_session
                WHERE status = ANY({openStatuses})
                  AND id IN (
                      SELECT session_id FROM game_session_member
                      WHERE hero_id = {heroId} AND member_status = {activeMember}
                  )
                ORDER BY id
                FOR UPDATE
                """
            )
            .Include(x => x.Members)
                .ThenInclude(x => x.Hero)
            .ToListAsync(cancellationToken);
    }

    public Task<Guid?> FindOpenSessionIdForHeroAsync(
        Guid heroId,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .GameSessionMembers.Where(member =>
                member.HeroId == heroId
                && member.MemberStatus == GameSessionMemberStatus.Active
                && GameSessionStatusExtensions.OpenStatuses.Contains(member.GameSession.Status)
            )
            .Select(member => (Guid?)member.SessionId)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<int> CountStuckSessionsAsync(
        DateTimeOffset inactiveSince,
        CancellationToken cancellationToken
    ) => StuckSessions(inactiveSince).CountAsync(cancellationToken);

    public async Task<IReadOnlyList<GameSession>> ListStuckSessionsAsync(
        DateTimeOffset inactiveSince,
        int limit,
        CancellationToken cancellationToken
    ) =>
        await StuckSessions(inactiveSince)
            .AsNoTracking()
            .Include(x => x.Members)
            // Oldest activity first; sessions without any activity date come first.
            .OrderBy(x => (x.LastActiveAt ?? x.StartedAt) != null)
            .ThenBy(x => x.LastActiveAt ?? x.StartedAt)
            .ThenBy(x => x.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

    /// <summary>StuckSessionRules.IsStuck written as an expression EF Core translates to SQL.</summary>
    private IQueryable<GameSession> StuckSessions(DateTimeOffset inactiveSince) =>
        dbContext.GameSessions.Where(x =>
            (x.Status == GameSessionStatus.Pending || x.Status == GameSessionStatus.Active)
            && x.EndedAt == null
            && (
                (x.LastActiveAt ?? x.StartedAt) == null
                || (x.LastActiveAt ?? x.StartedAt) < inactiveSince
            )
        );

    public void Add(GameSession session) => dbContext.GameSessions.Add(session);

    public void RemoveMember(GameSessionMember member) =>
        dbContext.GameSessionMembers.Remove(member);

    public void AddMember(GameSessionMember member) => dbContext.GameSessionMembers.Add(member);

    public void AddTransition(GameSessionTransition transition) =>
        dbContext.GameSessionTransitions.Add(transition);

    public void AddIdempotencyKey(IdempotencyKey idempotencyKey) =>
        dbContext.IdempotencyKeys.Add(idempotencyKey);

    public void AddOutboxMessage(OutboxMessage message) => dbContext.OutboxMessages.Add(message);
}
