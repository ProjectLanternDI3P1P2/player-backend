using Player.Domain.Entities;
using PlayerEntity = Player.Domain.Entities.Player;

namespace Player.Domain.Repositories;

public interface IHeroRepository
{
    Task<IReadOnlyList<HeroClass>> ListHeroClassesAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<Hero>> ListActiveByPlayerIdAsync(
        Guid playerId,
        CancellationToken cancellationToken
    );
    Task<IReadOnlyList<HeroRankingProfile>> ListRankingProfilesAsync(
        IReadOnlyCollection<Guid> heroIds,
        CancellationToken cancellationToken
    );
    Task<Guid?> GetSelectedHeroIdAsync(Guid playerId, CancellationToken cancellationToken);
    Task<IdempotencyKey?> GetIdempotencyKeyAsync(Guid key, CancellationToken cancellationToken);
    Task<Hero?> GetHeroByIdAsync(Guid heroId, CancellationToken cancellationToken);

    /// <summary>Read-only hero with its class and unlocked skills, deleted or not.</summary>
    Task<Hero?> GetCombatantByIdAsync(Guid heroId, CancellationToken cancellationToken);
    Task<Hero?> GetActiveByIdAndPlayerIdAsync(
        Guid heroId,
        Guid playerId,
        CancellationToken cancellationToken
    );
    Task<Hero?> GetByIdAndPlayerIdForUpdateAsync(
        Guid heroId,
        Guid playerId,
        CancellationToken cancellationToken
    );
    Task<DateTimeOffset?> GetDeletedAtAsync(
        Guid heroId,
        Guid playerId,
        CancellationToken cancellationToken
    );
    Task<PlayerEntity?> GetPlayerForUpdateAsync(Guid playerId, CancellationToken cancellationToken);
    Task<HeroClass?> GetHeroClassAsync(string classCode, CancellationToken cancellationToken);
    Task<Skill?> GetFirstSkillAsync(string classCode, CancellationToken cancellationToken);
    Task<int> CountActiveHeroesAsync(Guid playerId, CancellationToken cancellationToken);

    /// <summary>Ignores case and deleted heroes, and the hero being renamed when there is one.</summary>
    Task<bool> HeroNameExistsAsync(
        Guid playerId,
        string name,
        Guid? exceptHeroId,
        CancellationToken cancellationToken
    );
    void AddHero(Hero hero);
    void AddOutboxMessage(OutboxMessage message);
    void AddIdempotencyKey(IdempotencyKey idempotencyKey);
}
