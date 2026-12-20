using MediatR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Player.Application.Features.MatchmakingUseCase;
using Player.Application.Features.MatchmakingUseCase.FormMatchmakingGroups;
using Player.Domain.Services;
using Player.Presentation.Hubs;

namespace Player.Test.Presentation.Hubs;

public sealed class MatchmakingWorkerTests
{
    [Fact]
    public async Task AFormedMatch_IsAnnouncedToEachPlayerOnTheirOwnGroup()
    {
        Guid sessionId = Guid.NewGuid();
        Guid[] players = [Guid.NewGuid(), Guid.NewGuid()];
        var sender = new Mock<ISender>();
        sender
            .Setup(service =>
                service.Send<IReadOnlyList<FormedMatch>>(
                    It.IsAny<FormMatchmakingGroupsCommand>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([new FormedMatch(sessionId, players)]);
        ServiceProvider services = new ServiceCollection()
            .AddSingleton(sender.Object)
            .BuildServiceProvider();
        var proxies = players.ToDictionary(player => player, _ => new Mock<IClientProxy>());
        var clients = new Mock<IHubClients>();
        foreach ((Guid player, Mock<IClientProxy> proxy) in proxies)
            clients.Setup(value => value.Group($"player:{player}")).Returns(proxy.Object);
        var hub = new Mock<IHubContext<PlayerHub>>();
        hub.SetupGet(value => value.Clients).Returns(clients.Object);
        var worker = new MatchmakingWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            hub.Object,
            new MatchmakingRules(),
            NullLogger<MatchmakingWorker>.Instance
        );

        await worker.FormAndAnnounceAsync(TestContext.Current.CancellationToken);

        foreach (Mock<IClientProxy> proxy in proxies.Values)
        {
            proxy.Verify(
                value =>
                    value.SendCoreAsync(
                        nameof(MatchFound),
                        It.Is<object?[]>(arguments =>
                            arguments.Length == 1
                            && ((MatchFound)arguments[0]!).SessionId == sessionId
                        ),
                        It.IsAny<CancellationToken>()
                    ),
                Times.Once
            );
        }
    }

    [Fact]
    public async Task NoMatch_AnnouncesNothing()
    {
        var sender = new Mock<ISender>();
        sender
            .Setup(service =>
                service.Send<IReadOnlyList<FormedMatch>>(
                    It.IsAny<FormMatchmakingGroupsCommand>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([]);
        ServiceProvider services = new ServiceCollection()
            .AddSingleton(sender.Object)
            .BuildServiceProvider();
        var hub = new Mock<IHubContext<PlayerHub>>(MockBehavior.Strict);
        var worker = new MatchmakingWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            hub.Object,
            new MatchmakingRules(),
            NullLogger<MatchmakingWorker>.Instance
        );

        await worker.FormAndAnnounceAsync(TestContext.Current.CancellationToken);

        hub.VerifyNoOtherCalls();
    }
}
