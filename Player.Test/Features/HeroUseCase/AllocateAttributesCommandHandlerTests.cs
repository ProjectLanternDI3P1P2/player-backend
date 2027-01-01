using FluentAssertions;
using Moq;
using Player.Application.Features.HeroUseCase.AllocateAttributes;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Test.Features.HeroUseCase;

public sealed class AllocateAttributesCommandHandlerTests
{
    [Theory]
    [InlineData(GameSessionStatus.Pending)]
    [InlineData(GameSessionStatus.Active)]
    [InlineData(GameSessionStatus.Paused)]
    public async Task ReassigningDuringARun_PreservesThePreviousAllocation(GameSessionStatus status)
    {
        var hero = new Hero
        {
            Id = Guid.NewGuid(),
            PlayerId = Guid.NewGuid(),
            Level = 9,
            AllocatedEndurance = 16,
        };
        var heroes = new Mock<IHeroRepository>();
        var sessions = new Mock<IGameSessionRepository>();
        var token = TestContext.Current.CancellationToken;
        heroes
            .Setup(x => x.GetByIdAndPlayerIdForUpdateAsync(hero.Id, hero.PlayerId, token))
            .ReturnsAsync(hero);
        sessions
            .Setup(x => x.ListOpenSessionsForHeroForUpdateAsync(hero.Id, token))
            .ReturnsAsync(new GameSession[] { new() { Status = status } });
        var handler = new AllocateAttributesCommandHandler(heroes.Object, sessions.Object);
        Func<Task> change = () =>
            handler.Handle(new(hero.PlayerId, hero.Id, new(16, 0, 0, 0)), token);
        await change.Should().ThrowAsync<ConflictException>();
        AttributePoints.Spent(hero).Should().Be(new AttributePoints(0, 16, 0, 0));
    }
}
