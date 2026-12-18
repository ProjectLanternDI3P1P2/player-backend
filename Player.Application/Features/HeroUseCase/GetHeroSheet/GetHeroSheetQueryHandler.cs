using MediatR;
using Player.Domain.Entities;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.HeroUseCase.GetHeroSheet;

public sealed class GetHeroSheetQueryHandler(IHeroRepository repository)
    : IRequestHandler<GetHeroSheetQuery, HeroSheet?>
{
    public async Task<HeroSheet?> Handle(
        GetHeroSheetQuery request,
        CancellationToken cancellationToken
    )
    {
        Hero? hero = await repository.GetActiveByIdAndPlayerIdAsync(
            request.HeroId,
            request.PlayerId,
            cancellationToken
        );
        if (hero is null)
        {
            DateTimeOffset? deletedAt = await repository.GetDeletedAtAsync(
                request.HeroId,
                request.PlayerId,
                cancellationToken
            );
            if (deletedAt is not null)
                throw new ResourceDeletedException(
                    $"Hero '{request.HeroId}' has been deleted.",
                    request.HeroId,
                    deletedAt.Value
                );

            return null;
        }

        CombatantStats stats = CombatantStatsCalculator.Calculate(hero, hero.HeroClass);
        return new HeroSheet(
            hero.Id,
            hero.Name,
            hero.ClassCode,
            hero.Level,
            hero.CreatedAt,
            new HeroAttributes(hero.Strength, hero.Endurance, hero.Agility, hero.Intelligence),
            stats.MaxHp,
            stats.MaxMana,
            stats.Attack,
            stats.Speed,
            hero.HeroSkills.OrderBy(skill => skill.SkillCode)
                .Select(skill => new HeroAbility(
                    skill.SkillCode,
                    skill.Skill.Label,
                    skill.Skill.TargetingType
                ))
                .ToList(),
            HeroAppearance.From(hero),
            hero.DungeonLevel
        );
    }
}
