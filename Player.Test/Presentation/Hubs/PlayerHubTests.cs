using System.Text.Json;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.SignalR;
using Moq;
using Player.Application.Features.GameSessionUseCase;
using Player.Application.Features.GameSessionUseCase.CreateSoloLobby;
using Player.Presentation.Authentication;
using Player.Presentation.Hubs;

namespace Player.Test.Presentation.Hubs;

public sealed class PlayerHubTests
{
    [Fact]
    public void CreateSoloLobbyRequest_AllowsTheClientRouteIdentityToBeIgnored()
    {
        string payload =
            """{"commandId":"8dd2687e-1e1e-4872-a7a2-df9d27fd4e72","playerId":"me","heroId":"c2fb33cc-5da3-4b94-a756-d910a4ccde98"}""";

        Action deserialize = () =>
            JsonSerializer.Deserialize<CreateSoloLobbyRequest>(
                payload,
                new JsonSerializerOptions(JsonSerializerDefaults.Web)
            );

        deserialize.Should().NotThrow();
    }

    [Fact]
    public async Task CreateSoloLobby_AddsTheCallerToTheAuthorizedGroupAndBroadcastsTheSnapshot()
    {
        Guid playerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        Guid sessionId = Guid.NewGuid();
        var createdAt = new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);
        var sender = new Mock<ISender>();
        sender
            .Setup(service =>
                service.Send<GameSessionSnapshot>(
                    It.IsAny<CreateSoloLobbyCommand>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new GameSessionSnapshot(
                    sessionId,
                    playerId,
                    "Lobby",
                    "Solo",
                    [new SessionHero(heroId, "Merlin", "mage", 1)],
                    null,
                    null,
                    null,
                    createdAt,
                    createdAt.AddMinutes(1),
                    createdAt.AddMinutes(2),
                    createdAt.AddMinutes(3),
                    false
                )
            );
        var context = new Mock<HubCallerContext>();
        context.SetupGet(value => value.ConnectionId).Returns("connection-1");
        var groups = new Mock<IGroupManager>();
        var clients = new Mock<IHubCallerClients>();
        var proxy = new Mock<IClientProxy>();
        var currentPlayer = new Mock<ICurrentPlayerResolver>();
        currentPlayer
            .Setup(resolver =>
                resolver.ResolveAsync(
                    It.IsAny<Microsoft.AspNetCore.Http.HttpContext?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(playerId);
        string groupName = $"session:{sessionId}";
        clients.Setup(value => value.Group(groupName)).Returns(proxy.Object);
        var hub = new PlayerHub(sender.Object, currentPlayer.Object)
        {
            Context = context.Object,
            Groups = groups.Object,
            Clients = clients.Object,
        };

        SessionCommandAcknowledgement acknowledgement = await hub.CreateSoloLobby(
            new CreateSoloLobbyRequest(Guid.NewGuid(), heroId, null)
        );

        acknowledgement.Accepted.Should().BeTrue();
        acknowledgement.Session!.State.Should().Be("Lobby");
        acknowledgement.Session.CreatedAt.Should().Be(createdAt);
        acknowledgement.Session.StartedAt.Should().Be(createdAt.AddMinutes(1));
        acknowledgement.Session.LastActiveAt.Should().Be(createdAt.AddMinutes(2));
        acknowledgement.Session.EndedAt.Should().Be(createdAt.AddMinutes(3));
        groups.Verify(
            value =>
                value.AddToGroupAsync("connection-1", groupName, It.IsAny<CancellationToken>()),
            Times.Once
        );
        proxy.Verify(
            value =>
                value.SendCoreAsync(
                    nameof(SessionStateChanged),
                    It.Is<object?[]>(arguments => arguments.Length == 1),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }
}
