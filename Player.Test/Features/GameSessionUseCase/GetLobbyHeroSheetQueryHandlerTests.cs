using FluentAssertions;
using MediatR;
using Moq;
using Player.Application.Features.GameSessionUseCase.GetLobbyHeroSheet;
using Player.Application.Features.HeroUseCase;
using Player.Application.Features.HeroUseCase.GetHeroSheet;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Repositories;

namespace Player.Test.Features.GameSessionUseCase;

public sealed class GetLobbyHeroSheetQueryHandlerTests
{
    [Theory]
    [InlineData(true, true, true, GameSessionStatus.Lobby, true)]
    [InlineData(false, true, true, GameSessionStatus.Lobby, false)]
    [InlineData(true, false, true, GameSessionStatus.Lobby, false)]
    [InlineData(true, true, false, GameSessionStatus.Lobby, false)]
    [InlineData(true, true, true, GameSessionStatus.Abandoned, false)]
    public async Task Handle_OnlyResolvesSheetsForPresentLobbyMembers(
        bool knownCaller,
        bool callerPresent,
        bool targetPresent,
        GameSessionStatus status,
        bool allowed
    )
    {
        var caller = Member(callerPresent);
        var target = Member(targetPresent);
        var lobby = new GameSession
        {
            Id = Guid.NewGuid(),
            Status = status,
            Members = [caller, target],
        };
        var sessions = new Mock<IGameSessionRepository>();
        sessions
            .Setup(repository => repository.GetByIdAsync(lobby.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(lobby);
        var sender = new Mock<ISender>();
        var query = new GetHeroSheetQuery(target.Hero.PlayerId, target.HeroId);
        var sheet = new HeroSheet(
            target.HeroId,
            "Rune",
            "mage",
            1,
            DateTimeOffset.UnixEpoch,
            new HeroAttributes(1, 1, 1, 1),
            10,
            5,
            2,
            1,
            [],
            HeroAppearance.From(target.Hero)
        );
        sender.Setup(bus => bus.Send(query, It.IsAny<CancellationToken>())).ReturnsAsync(sheet);
        var handler = new GetLobbyHeroSheetQueryHandler(sessions.Object, sender.Object);

        var result = await handler.Handle(
            new GetLobbyHeroSheetQuery(
                knownCaller ? caller.Hero.PlayerId : Guid.NewGuid(),
                lobby.Id,
                target.HeroId
            ),
            TestContext.Current.CancellationToken
        );

        result.Should().Be(allowed ? sheet : null);
        sender.Verify(
            bus => bus.Send(query, It.IsAny<CancellationToken>()),
            allowed ? Times.Once() : Times.Never()
        );
        sender.VerifyNoOtherCalls();
    }

    private static GameSessionMember Member(bool present)
    {
        var hero = new Hero
        {
            Id = Guid.NewGuid(),
            PlayerId = Guid.NewGuid(),
            Name = "Rune",
            ClassCode = "mage",
        };
        return new GameSessionMember
        {
            Hero = hero,
            HeroId = hero.Id,
            MemberStatus = present ? GameSessionMemberStatus.Active : GameSessionMemberStatus.Left,
        };
    }
}
