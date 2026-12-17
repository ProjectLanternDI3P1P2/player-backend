using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;
using Player.Application.Features.GameSessionUseCase.ListStuckSessions;
using Player.Application.Features.GameSessionUseCase.StuckSessions;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Test.Features.GameSessionUseCase;

public sealed class ListStuckSessionsQueryHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Handle_ReadsSessionsInactiveSinceTheThreshold_MapsTheBlockedHeroes()
    {
        var repository = new Mock<IGameSessionRepository>();
        Guid blockedHeroId = Guid.NewGuid();
        var session = new GameSession
        {
            Id = Guid.NewGuid(),
            Status = GameSessionStatus.Active,
            Mode = "Solo",
            LastActiveAt = Now.AddMinutes(-45),
            Members =
            [
                new GameSessionMember
                {
                    HeroId = blockedHeroId,
                    MemberStatus = GameSessionMemberStatus.Active,
                },
                new GameSessionMember
                {
                    HeroId = Guid.NewGuid(),
                    MemberStatus = GameSessionMemberStatus.Left,
                    LeftAt = Now.AddMinutes(-40),
                },
            ],
        };
        repository
            .Setup(x =>
                x.CountStuckSessionsAsync(Now.AddMinutes(-30), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(1);
        repository
            .Setup(x =>
                x.ListStuckSessionsAsync(Now.AddMinutes(-30), 500, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync([session]);
        var handler = new ListStuckSessionsQueryHandler(
            repository.Object,
            Mock.Of<IClock>(clock => clock.UtcNow == Now),
            Options.Create(new StuckSessionsOptions { InactivityThresholdMinutes = 30 })
        );

        StuckSessionReport report = await handler.Handle(
            new ListStuckSessionsQuery(),
            TestContext.Current.CancellationToken
        );

        report.TotalCount.Should().Be(1);
        report.InactivityThresholdMinutes.Should().Be(30);
        report.GeneratedAt.Should().Be(Now);
        report.Sessions.Should().ContainSingle();
        StuckSessionSummary summary = report.Sessions.Single();
        summary.InactiveForSeconds.Should().Be(2700);
        summary.BlockedHeroIds.Should().Equal(blockedHeroId);
    }
}
