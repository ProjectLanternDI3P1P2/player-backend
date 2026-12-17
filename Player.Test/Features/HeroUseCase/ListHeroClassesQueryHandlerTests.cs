using FluentAssertions;
using Moq;
using Player.Application.Features.HeroUseCase.ListHeroClasses;
using Player.Domain.Entities;
using Player.Domain.Repositories;

namespace Player.Test.Features.HeroUseCase;

public sealed class ListHeroClassesQueryHandlerTests
{
    [Fact]
    public async Task Handle_ReturnsClassDescriptionsBaseHealthAndStartingStats()
    {
        var repository = new Mock<IHeroRepository>();
        repository
            .Setup(x => x.ListHeroClassesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                Class("mage", 45),
                Class("warrior", 60),
                Class("shaman", 50),
                Class("unknown", 70),
            ]);
        var handler = new ListHeroClassesQueryHandler(repository.Object);

        IReadOnlyList<HeroClassSummary> result = await handler.Handle(
            new ListHeroClassesQuery(),
            TestContext.Current.CancellationToken
        );

        result
            .Should()
            .Equal(
                new HeroClassSummary("mage", "Label", "Description", 45, 99, 60),
                new HeroClassSummary("warrior", "Label", "Description", 60, 156, 21),
                new HeroClassSummary("shaman", "Label", "Description", 50, 128, 51),
                // No starting attributes: the client shows nothing rather than a wrong value.
                new HeroClassSummary("unknown", "Label", "Description", 70, null, null)
            );
    }

    private static HeroClass Class(string code, int baseHealth) =>
        new()
        {
            Code = code,
            Label = "Label",
            Description = "Description",
            BaseHealth = baseHealth,
        };
}
