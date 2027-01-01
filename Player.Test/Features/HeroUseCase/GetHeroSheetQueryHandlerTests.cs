using FluentAssertions;
using Moq;
using Player.Application.Features.HeroUseCase;
using Player.Application.Features.HeroUseCase.GetHeroSheet;
using Player.Domain.Entities;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;

namespace Player.Test.Features.HeroUseCase;

public sealed class GetHeroSheetQueryHandlerTests
{
    [Fact]
    public async Task Handle_OwnedHero_ReturnsItsAttributesLevelStatsAndOrderedAbilities()
    {
        Guid playerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        DateTimeOffset createdAt = new(2026, 9, 29, 12, 0, 0, TimeSpan.Zero);
        var repository = new Mock<IHeroRepository>();
        repository
            .Setup(x =>
                x.GetActiveByIdAndPlayerIdAsync(heroId, playerId, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(
                new Hero
                {
                    Id = heroId,
                    Name = "Aldric",
                    ClassCode = "warrior",
                    Level = 4,
                    Strength = 10,
                    Endurance = 3,
                    Agility = 4,
                    Intelligence = 2,
                    CreatedAt = createdAt,
                    HeroClass = new HeroClass { BaseHealth = 60 },
                    HeroSkills =
                    [
                        new HeroSkill
                        {
                            SkillCode = "warrior-strike",
                            Skill = new Skill { Label = "Strike", TargetingType = "SingleEnemy" },
                        },
                        new HeroSkill
                        {
                            SkillCode = "warrior-guard",
                            Skill = new Skill { Label = "Guard", TargetingType = "Self" },
                        },
                    ],
                }
            );
        var handler = new GetHeroSheetQueryHandler(repository.Object);

        HeroSheet? result = await handler.Handle(
            new GetHeroSheetQuery(playerId, heroId),
            TestContext.Current.CancellationToken
        );

        result
            .Should()
            .BeEquivalentTo(
                new HeroSheet(
                    heroId,
                    "Aldric",
                    "warrior",
                    4,
                    createdAt,
                    new HeroAttributes(10, 3, 4, 2),
                    // Level 4: the level-1 values (78, 6, 10, 4) grow by 30 %, like in a fight.
                    101,
                    8,
                    13,
                    5,
                    [
                        new HeroAbility("warrior-guard", "Guard", "Self"),
                        new HeroAbility("warrior-strike", "Strike", "SingleEnemy"),
                    ],
                    HeroAppearance.Default,
                    PointBudget: 6,
                    Allocated: new(0, 0, 0, 0),
                    AttributePower: new(12, 3, 5, 2)
                )
            );
    }

    [Fact]
    public async Task Handle_HeroNotOwnedByPlayer_ReturnsNull()
    {
        var repository = new Mock<IHeroRepository>();
        repository
            .Setup(x =>
                x.GetActiveByIdAndPlayerIdAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync((Hero?)null);
        var handler = new GetHeroSheetQueryHandler(repository.Object);

        HeroSheet? result = await handler.Handle(
            new GetHeroSheetQuery(Guid.NewGuid(), Guid.NewGuid()),
            TestContext.Current.CancellationToken
        );

        result.Should().BeNull();
    }

    [Fact]
    public async Task Handle_DeletedHero_SignalsTheDeletionInsteadOfReturningNull()
    {
        Guid playerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        DateTimeOffset deletedAt = new(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);
        var repository = new Mock<IHeroRepository>();
        repository
            .Setup(x => x.GetDeletedAtAsync(heroId, playerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(deletedAt);
        var handler = new GetHeroSheetQueryHandler(repository.Object);

        Func<Task> act = () =>
            handler.Handle(
                new GetHeroSheetQuery(playerId, heroId),
                TestContext.Current.CancellationToken
            );

        (await act.Should().ThrowAsync<ResourceDeletedException>())
            .Which.Should()
            .BeEquivalentTo(new { ResourceId = heroId, DeletedAt = deletedAt });
    }
}
