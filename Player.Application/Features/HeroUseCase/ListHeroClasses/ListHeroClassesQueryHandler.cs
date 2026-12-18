using MediatR;
using Player.Domain.Entities;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.HeroUseCase.ListHeroClasses;

public sealed class ListHeroClassesQueryHandler(IHeroRepository repository)
    : IRequestHandler<ListHeroClassesQuery, IReadOnlyList<HeroClassSummary>>
{
    public async Task<IReadOnlyList<HeroClassSummary>> Handle(
        ListHeroClassesQuery request,
        CancellationToken cancellationToken
    )
    {
        IReadOnlyList<HeroClass> heroClasses = await repository.ListHeroClassesAsync(
            cancellationToken
        );

        return heroClasses.Select(ToSummary).ToList();
    }

    // The class picker shows what a new hero of the class starts with, not the bare class base.
    private static HeroClassSummary ToSummary(HeroClass heroClass)
    {
        HeroStartingAttributes? attributes = HeroStartingAttributes.ForClass(heroClass.Code);
        CombatantStats? starting = attributes is null
            ? null
            : CombatantStatsCalculator.Calculate(
                new Hero
                {
                    ClassCode = heroClass.Code,
                    Level = 1,
                    Strength = attributes.Strength,
                    Endurance = attributes.Endurance,
                    Agility = attributes.Agility,
                    Intelligence = attributes.Intelligence,
                },
                heroClass
            );

        return new HeroClassSummary(
            heroClass.Code,
            heroClass.Label,
            heroClass.Description,
            heroClass.BaseHealth,
            starting?.MaxHp,
            starting?.MaxMana
        );
    }
}
