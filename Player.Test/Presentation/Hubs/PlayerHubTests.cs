using System.Text.Json;
using FluentAssertions;
using Grpc.Core;
using MediatR;
using Microsoft.AspNetCore.SignalR;
using Moq;
using Player.Application.Features.GameSessionUseCase;
using Player.Application.Features.GameSessionUseCase.CreateSoloLobby;
using Player.Application.Features.GameSessionUseCase.GetSessionSnapshot;
using Player.Application.Features.GameSessionUseCase.JoinLobby;
using Player.Application.Features.GameSessionUseCase.LeaveLobby;
using Player.Application.Features.MatchmakingUseCase;
using Player.Application.Features.MatchmakingUseCase.CancelMatchmaking;
using Player.Application.Features.MatchmakingUseCase.StartMatchmaking;
using Player.Presentation.Authentication;
using Player.Presentation.Grpc.Clients;
using Player.Presentation.Hubs;
using Reward.Contracts.V1;

namespace Player.Test.Presentation.Hubs;

public sealed class PlayerHubTests
{
    [Fact]
    public void CreateSoloLobbyRequest_AllowsTheClientRouteIdentityToBeIgnored()
    {
        string payload =
            """{"commandId":"8dd2687e-1e1e-4872-a7a2-df9d27fd4e72","playerId":"me","heroId":"c2fb33cc-5da3-4b94-a756-d910a4ccde98"}""";

        Action deserialize = () =>
            JsonSerializer.Deserialize<CreateSoloLobbyRequest>(payload, JsonSerializerOptions.Web);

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

    [Theory]
    [InlineData(true, "Lobby", true)]
    [InlineData(false, "Lobby", false)]
    [InlineData(true, "Active", false)]
    public async Task GetSessionSnapshot_OnlyReadsEquipmentForAnOptedInLobby(
        bool includeEquipment,
        string state,
        bool readsEquipment
    )
    {
        Guid playerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        Guid sessionId = Guid.NewGuid();
        var sender = new Mock<ISender>();
        sender
            .Setup(service =>
                service.Send(
                    It.Is<GetSessionSnapshotQuery>(query =>
                        query.PlayerId == playerId && query.SessionId == sessionId
                    ),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new GameSessionSnapshot(
                    sessionId,
                    playerId,
                    state,
                    "Solo",
                    [new SessionHero(heroId, "Merlin", "mage", 1)],
                    null,
                    null,
                    null,
                    DateTimeOffset.UnixEpoch,
                    null,
                    null,
                    null,
                    false
                )
            );
        var player = new Mock<ICurrentPlayerResolver>();
        player
            .Setup(resolver =>
                resolver.ResolveAsync(
                    It.IsAny<Microsoft.AspNetCore.Http.HttpContext?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(playerId);
        var context = new Mock<HubCallerContext>();
        context.SetupGet(value => value.ConnectionId).Returns("connection-1");
        var groups = new Mock<IGroupManager>();

        var reward = new Mock<RewardInventoryService.RewardInventoryServiceClient>();
        var blade = new EquippedItem
        {
            ItemInstanceId = Guid.NewGuid().ToString(),
            Type = "TWO_HANDED_SWORD",
            Name = "Moonblade",
            VisualKey = "twinblade",
            Rarity = "RARE",
            Modifiers =
            {
                new CombatModifier
                {
                    Stat = "ATTACK",
                    Value = 3,
                    Type = "FLAT",
                },
            },
        };
        var reply = new ActiveEquipmentReply
        {
            HeroId = heroId.ToString(),
            ActiveWeaponBaseDamage = 24,
            Slots =
            {
                new ActiveEquipmentSlot { SlotName = "RIGHT_HAND", EquippedItem = blade },
                new ActiveEquipmentSlot { SlotName = "LEFT_HAND", EquippedItem = blade },
                new ActiveEquipmentSlot(),
            },
        };
        reward
            .Setup(client =>
                client.GetActiveEquipmentAsync(
                    It.Is<GetActiveEquipmentRequest>(request =>
                        request.HeroId == heroId.ToString()
                    ),
                    null,
                    It.IsAny<DateTime?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                new AsyncUnaryCall<ActiveEquipmentReply>(
                    Task.FromResult(reply),
                    Task.FromResult(new Metadata()),
                    () => Status.DefaultSuccess,
                    () => new Metadata(),
                    () => { }
                )
            );

        var reader = new LobbyEquipmentReader(reward.Object);
        var hub = new PlayerHub(sender.Object, player.Object, reader)
        {
            Context = context.Object,
            Groups = groups.Object,
        };
        var result = await hub.GetSessionSnapshot(
            new SessionSnapshotRequest(sessionId, includeEquipment)
        );

        var equipment = result.Session!.Members.Should().ContainSingle().Which.Equipment;
        if (readsEquipment)
        {
            equipment
                .Should()
                .ContainSingle()
                .Which.Should()
                .Be(
                    new SessionEquipmentItem(blade.Type, blade.Name, blade.Rarity)
                    {
                        VisualKey = blade.VisualKey,
                    }
                );
            var sheet = await reader.ReadSheetAsync(heroId, TestContext.Current.CancellationToken);
            var item = sheet!.Items.Should().ContainSingle().Which;
            item.EquippedSlots.Select(slot => slot.Name).Should().Equal("RIGHT_HAND", "LEFT_HAND");
            item.VisualKey.Should().Be(blade.VisualKey);
            item.Stats.Should().Equal(new LobbySheetModifier("ATTACK", 3, "FLAT"));
            sheet.ActiveWeaponBaseDamage.Should().Be(24);

            reply.ClearActiveWeaponBaseDamage();
            var oldSheet = await reader.ReadSheetAsync(
                heroId,
                TestContext.Current.CancellationToken
            );
            oldSheet!.ActiveWeaponBaseDamage.Should().BeNull();
        }
        else
            equipment.Should().BeNull();
    }

    [Theory]
    [InlineData("Lobby", true, true)]
    [InlineData("Lobby", false, false)]
    [InlineData("Active", true, false)]
    public async Task RefreshLobbyEquipment_OnlyBroadcastsTheCallersHeroInAWaitingLobby(
        string state,
        bool isMember,
        bool broadcasts
    )
    {
        var callerId = Guid.NewGuid();
        var heroId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var member = new SessionHero(heroId, "Merlin", "mage", 1, PlayerId: callerId);
        var other = new SessionHero(
            Guid.NewGuid(),
            "Aldric",
            "warrior",
            1,
            PlayerId: Guid.NewGuid()
        );
        var snapshot = new GameSessionSnapshot(
            sessionId,
            other.PlayerId,
            state,
            "Solo",
            isMember ? [other, member] : [other],
            null,
            null,
            null,
            DateTimeOffset.UnixEpoch,
            null,
            null,
            null,
            false
        );
        var sender = new Mock<ISender>();
        sender
            .Setup(bus =>
                bus.Send(
                    new GetSessionSnapshotQuery(callerId, sessionId),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(snapshot);
        var player = new Mock<ICurrentPlayerResolver>();
        player
            .Setup(resolver => resolver.ResolveAsync(null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(callerId);

        var reward = new Mock<RewardInventoryService.RewardInventoryServiceClient>();
        var reply = new ActiveEquipmentReply
        {
            HeroId = heroId.ToString(),
            Slots =
            {
                new ActiveEquipmentSlot
                {
                    EquippedItem = new EquippedItem
                    {
                        ItemInstanceId = Guid.NewGuid().ToString(),
                        Type = "SWORD",
                        Name = "Moonblade",
                        VisualKey = "twinblade",
                        Rarity = "RARE",
                    },
                },
            },
        };
        reward
            .Setup(client =>
                client.GetActiveEquipmentAsync(
                    It.Is<GetActiveEquipmentRequest>(request =>
                        request.HeroId == heroId.ToString()
                    ),
                    null,
                    It.IsAny<DateTime?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                new AsyncUnaryCall<ActiveEquipmentReply>(
                    Task.FromResult(reply),
                    Task.FromResult(new Metadata()),
                    () => Status.DefaultSuccess,
                    () => new Metadata(),
                    () => { }
                )
            );

        var others = new Mock<IClientProxy>();
        var clients = new Mock<IHubCallerClients>();
        clients.Setup(value => value.OthersInGroup($"session:{sessionId}")).Returns(others.Object);
        var hub = new PlayerHub(
            sender.Object,
            player.Object,
            new LobbyEquipmentReader(reward.Object)
        )
        {
            Context = new Mock<HubCallerContext>().Object,
            Clients = clients.Object,
        };

        await hub.RefreshLobbyEquipment(new LobbyEquipmentRefreshRequest(sessionId));

        if (!broadcasts)
        {
            reward.VerifyNoOtherCalls();
            clients.VerifyNoOtherCalls();
            return;
        }

        others.Verify(
            proxy =>
                proxy.SendCoreAsync(
                    nameof(LobbyEquipmentChanged),
                    It.Is<object?[]>(args =>
                        args.Length == 1
                        && args[0] is LobbyEquipmentChanged
                        && ((LobbyEquipmentChanged)args[0]!).SessionId == sessionId
                        && ((LobbyEquipmentChanged)args[0]!).HeroId == heroId
                        && ((LobbyEquipmentChanged)args[0]!).Equipment.Single().Name == "Moonblade"
                    ),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );

        reply.Slots.Clear();
        await hub.RefreshLobbyEquipment(new LobbyEquipmentRefreshRequest(sessionId));
        others.Verify(
            proxy =>
                proxy.SendCoreAsync(
                    nameof(LobbyEquipmentChanged),
                    It.Is<object?[]>(args =>
                        args.Length == 1
                        && args[0] is LobbyEquipmentChanged
                        && ((LobbyEquipmentChanged)args[0]!).Equipment.Count == 0
                    ),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Theory]
    [InlineData(StatusCode.NotFound, true)]
    [InlineData(StatusCode.Unavailable, false)]
    public async Task LobbyEquipment_SeparatesEmptyInventoryFromRewardsBeingUnavailable(
        StatusCode status,
        bool isEmpty
    )
    {
        var reward = new Mock<RewardInventoryService.RewardInventoryServiceClient>();
        reward
            .Setup(client =>
                client.GetActiveEquipmentAsync(
                    It.IsAny<GetActiveEquipmentRequest>(),
                    null,
                    It.IsAny<DateTime?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Throws(new RpcException(new Status(status, "test")));
        var reader = new LobbyEquipmentReader(reward.Object);
        var result = await reader.ReadAsync(
            new SessionHero(Guid.NewGuid(), "Merlin", "mage", 1),
            TestContext.Current.CancellationToken
        );

        if (isEmpty)
            result.Equipment.Should().BeEmpty();
        else
            result.Equipment.Should().BeNull();
    }

    [Fact]
    public async Task JoinLobby_PutsTheCallerInTheLobbyGroupAndTellsEveryone()
    {
        (PlayerHub hub, Mock<IGroupManager> groups, Mock<IClientProxy> proxy, Guid sessionId) =
            Arrange<JoinLobbyCommand>();

        SessionCommandAcknowledgement acknowledgement = await hub.JoinLobby(
            new JoinLobbyRequest(Guid.NewGuid(), "K7M2QX", Guid.NewGuid())
        );

        acknowledgement.Accepted.Should().BeTrue();
        acknowledgement.Session!.InviteCode.Should().Be("K7M2QX");
        groups.Verify(
            value =>
                value.AddToGroupAsync(
                    "connection-1",
                    $"session:{sessionId}",
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        proxy.Verify(
            value =>
                value.SendCoreAsync(
                    nameof(SessionStateChanged),
                    It.IsAny<object?[]>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task LeaveLobby_TellsTheOthersThenStopsListening()
    {
        (PlayerHub hub, Mock<IGroupManager> groups, Mock<IClientProxy> proxy, Guid sessionId) =
            Arrange<LeaveLobbyCommand>();

        await hub.LeaveLobby(new LeaveLobbyRequest(Guid.NewGuid(), sessionId));

        proxy.Verify(
            value =>
                value.SendCoreAsync(
                    nameof(SessionStateChanged),
                    It.IsAny<object?[]>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        groups.Verify(
            value =>
                value.RemoveFromGroupAsync(
                    "connection-1",
                    $"session:{sessionId}",
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        groups.Verify(
            value =>
                value.AddToGroupAsync(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
    }

    [Fact]
    public async Task StartMatchmaking_ListensOnThePlayerGroupAndStopsWhenTheConnectionDrops()
    {
        Guid playerId = Guid.NewGuid();
        var sender = new Mock<ISender>();
        sender
            .Setup(service =>
                service.Send<MatchmakingStatus>(
                    It.IsAny<StartMatchmakingCommand>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(new MatchmakingStatus(true, Guid.NewGuid(), DateTimeOffset.UtcNow));
        var context = new Mock<HubCallerContext>();
        context.SetupGet(value => value.ConnectionId).Returns("connection-1");
        context.SetupGet(value => value.Items).Returns(new Dictionary<object, object?>());
        var groups = new Mock<IGroupManager>();
        var currentPlayer = new Mock<ICurrentPlayerResolver>();
        currentPlayer
            .Setup(resolver =>
                resolver.ResolveAsync(
                    It.IsAny<Microsoft.AspNetCore.Http.HttpContext?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(playerId);
        var hub = new PlayerHub(sender.Object, currentPlayer.Object)
        {
            Context = context.Object,
            Groups = groups.Object,
        };

        MatchmakingAcknowledgement acknowledgement = await hub.StartMatchmaking(
            new StartMatchmakingRequest(Guid.NewGuid())
        );
        await hub.OnDisconnectedAsync(null);

        acknowledgement.Status.Searching.Should().BeTrue();
        groups.Verify(
            value =>
                value.AddToGroupAsync(
                    "connection-1",
                    $"player:{playerId}",
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        sender.Verify(
            service =>
                service.Send<MatchmakingStatus>(
                    It.Is<CancelMatchmakingCommand>(command => command.PlayerId == playerId),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task OnDisconnected_WithoutASearch_CancelsNothing()
    {
        var sender = new Mock<ISender>(MockBehavior.Strict);
        var context = new Mock<HubCallerContext>();
        context.SetupGet(value => value.Items).Returns(new Dictionary<object, object?>());
        var hub = new PlayerHub(sender.Object, Mock.Of<ICurrentPlayerResolver>())
        {
            Context = context.Object,
        };

        await hub.OnDisconnectedAsync(null);

        sender.VerifyNoOtherCalls();
    }

    private static (
        PlayerHub Hub,
        Mock<IGroupManager> Groups,
        Mock<IClientProxy> Proxy,
        Guid SessionId
    ) Arrange<TCommand>()
        where TCommand : IRequest<GameSessionSnapshot>
    {
        Guid playerId = Guid.NewGuid();
        Guid sessionId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);
        var sender = new Mock<ISender>();
        sender
            .Setup(service =>
                service.Send<GameSessionSnapshot>(
                    It.IsAny<TCommand>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new GameSessionSnapshot(
                    sessionId,
                    playerId,
                    "Lobby",
                    "Solo",
                    [new SessionHero(Guid.NewGuid(), "Merlin", "mage", 1)],
                    null,
                    null,
                    null,
                    now,
                    null,
                    null,
                    null,
                    false,
                    InviteCode: "K7M2QX"
                )
            );
        var context = new Mock<HubCallerContext>();
        context.SetupGet(value => value.ConnectionId).Returns("connection-1");
        var groups = new Mock<IGroupManager>();
        var clients = new Mock<IHubCallerClients>();
        var proxy = new Mock<IClientProxy>();
        clients.Setup(value => value.Group($"session:{sessionId}")).Returns(proxy.Object);
        var currentPlayer = new Mock<ICurrentPlayerResolver>();
        currentPlayer
            .Setup(resolver =>
                resolver.ResolveAsync(
                    It.IsAny<Microsoft.AspNetCore.Http.HttpContext?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(playerId);
        var hub = new PlayerHub(sender.Object, currentPlayer.Object)
        {
            Context = context.Object,
            Groups = groups.Object,
            Clients = clients.Object,
        };
        return (hub, groups, proxy, sessionId);
    }
}
