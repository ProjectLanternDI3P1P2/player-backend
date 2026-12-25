using Microsoft.EntityFrameworkCore;
using Player.Domain.Entities;
using Player.Domain.Repositories;
using PlayerEntity = Player.Domain.Entities.Player;

namespace Player.Infrastructure.Persistence.Repositories;

public sealed class HeroRepository(PlayerDbContext dbContext) : IHeroRepository
{
    public async Task<IReadOnlyList<HeroClass>> ListHeroClassesAsync(
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .HeroClasses.AsNoTracking()
            .OrderBy(x => x.Code)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Hero>> ListActiveByPlayerIdAsync(
        Guid playerId,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .Heroes.AsNoTracking()
            .Include(x => x.HeroClass)
            .Include(x => x.SessionMembers)
                .ThenInclude(x => x.GameSession)
            .Where(x => x.PlayerId == playerId && !x.IsDeleted)
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Take(10)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<HeroRankingProfile>> ListRankingProfilesAsync(
        IReadOnlyCollection<Guid> heroIds,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .Heroes.AsNoTracking()
            .Where(hero =>
                heroIds.Contains(hero.Id) && (!hero.IsDeleted || hero.Player.AnonymizedAt != null)
            )
            .Select(hero => new
            {
                Hero = hero,
                Visible = hero.Player.AnonymizedAt == null && hero.Player.AccountStatus == "Active",
            })
            .Select(row => new HeroRankingProfile(
                row.Hero.Id,
                // A rebuild can read a historical hero after the owner has lost visibility.
                // Apply the same decision to all display fields, even on older rows.
                row.Visible
                    ? row.Hero.Name
                    : DeletedAccount.AnonymousHeroName,
                row.Hero.ClassCode,
                row.Visible ? row.Hero.Player.DisplayName : null,
                row.Visible ? row.Hero.Player.PublicHandle : null
            ))
            .ToListAsync(cancellationToken);

    public Task<Guid?> GetSelectedHeroIdAsync(Guid playerId, CancellationToken cancellationToken) =>
        dbContext
            .Players.AsNoTracking()
            .Where(player => player.Id == playerId)
            .Select(player => player.SelectedHeroId)
            .SingleOrDefaultAsync(cancellationToken);

    public Task<IdempotencyKey?> GetIdempotencyKeyAsync(
        Guid key,
        CancellationToken cancellationToken
    ) => dbContext.IdempotencyKeys.SingleOrDefaultAsync(x => x.Key == key, cancellationToken);

    public Task<Hero?> GetHeroByIdAsync(Guid heroId, CancellationToken cancellationToken) =>
        dbContext
            .Heroes.Include(x => x.HeroClass)
            .Include(x => x.HeroSkills)
            .SingleOrDefaultAsync(x => x.Id == heroId, cancellationToken);

    public Task<Hero?> GetCombatantByIdAsync(Guid heroId, CancellationToken cancellationToken) =>
        dbContext
            .Heroes.AsNoTracking()
            .Include(x => x.HeroClass)
            .Include(x => x.HeroSkills)
                .ThenInclude(x => x.Skill)
            .SingleOrDefaultAsync(x => x.Id == heroId, cancellationToken);

    public Task<Hero?> GetActiveByIdAndPlayerIdAsync(
        Guid heroId,
        Guid playerId,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .Heroes.AsNoTracking()
            .Include(x => x.HeroClass)
            .Include(x => x.HeroSkills)
                .ThenInclude(x => x.Skill)
            .Where(x => x.Id == heroId && x.PlayerId == playerId && !x.IsDeleted)
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>Includes soft-deleted heroes so that a replayed deletion stays idempotent.</summary>
    public Task<Hero?> GetByIdAndPlayerIdForUpdateAsync(
        Guid heroId,
        Guid playerId,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .Heroes.FromSql(
                $"SELECT * FROM hero WHERE id = {heroId} AND player_id = {playerId} FOR UPDATE"
            )
            .SingleOrDefaultAsync(cancellationToken);

    public Task<DateTimeOffset?> GetDeletedAtAsync(
        Guid heroId,
        Guid playerId,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .Heroes.AsNoTracking()
            .Where(x => x.Id == heroId && x.PlayerId == playerId && x.IsDeleted)
            .Select(x => (DateTimeOffset?)(x.DeletedAt ?? x.CreatedAt))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<PlayerEntity?> GetPlayerForUpdateAsync(
        Guid playerId,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .Players.FromSql(
                $"SELECT * FROM player WHERE id = {playerId} AND anonymized_at IS NULL FOR UPDATE"
            )
            .SingleOrDefaultAsync(cancellationToken);

    public Task<HeroClass?> GetHeroClassAsync(
        string classCode,
        CancellationToken cancellationToken
    ) => dbContext.HeroClasses.SingleOrDefaultAsync(x => x.Code == classCode, cancellationToken);

    public Task<Skill?> GetFirstSkillAsync(string classCode, CancellationToken cancellationToken) =>
        dbContext
            .Skills.OrderBy(x => x.Code)
            .FirstOrDefaultAsync(
                x => x.ClassCode == classCode && x.RequiredLevel == 1,
                cancellationToken
            );

    public Task<int> CountActiveHeroesAsync(Guid playerId, CancellationToken cancellationToken) =>
        dbContext.Heroes.CountAsync(x => x.PlayerId == playerId && !x.IsDeleted, cancellationToken);

    public Task<bool> HeroNameExistsAsync(
        Guid playerId,
        string name,
        Guid? exceptHeroId,
        CancellationToken cancellationToken
    )
    {
        string upperName = name.ToUpper();
        // EF Core cannot translate string.Equals with a StringComparison to SQL.
#pragma warning disable CA1862
        return dbContext.Heroes.AnyAsync(
            x =>
                x.PlayerId == playerId
                && !x.IsDeleted
                && x.Id != exceptHeroId
                && x.Name.ToUpper() == upperName,
            cancellationToken
        );
#pragma warning restore CA1862
    }

    public void AddHero(Hero hero) => dbContext.Heroes.Add(hero);

    public void AddOutboxMessage(OutboxMessage message) => dbContext.OutboxMessages.Add(message);

    public void AddIdempotencyKey(IdempotencyKey idempotencyKey) =>
        dbContext.IdempotencyKeys.Add(idempotencyKey);
}
