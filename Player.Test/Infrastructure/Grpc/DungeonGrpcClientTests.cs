using Dungeon.Contracts.V1;
using FluentAssertions;
using Google.Protobuf;
using Grpc.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using Player.Application.Ports;
using Player.Application.Statistics;
using Player.Infrastructure.Grpc;
using Player.Infrastructure.Grpc.Clients;
using Player.Infrastructure.Grpc.Configuration;

namespace Player.Test.Infrastructure.Grpc;

public sealed class DungeonGrpcClientTests
{
    [Fact]
    public async Task StartRunAsync_SendsTheSessionAndParticipants_AndMapsTheRun()
    {
        Guid commandId = Guid.NewGuid();
        Guid sessionId = Guid.NewGuid();
        Guid firstHeroId = Guid.NewGuid();
        Guid secondHeroId = Guid.NewGuid();
        Guid firstPlayerId = Guid.NewGuid();
        Guid secondPlayerId = Guid.NewGuid();
        Guid runId = Guid.NewGuid();
        Guid groupId = Guid.NewGuid();
        const string seed = "A1B2C3D4E5F6G";
        var client = CreateClient(
            CreateCall(
                new CreateDungeonRunResponse
                {
                    RunId = runId.ToString(),
                    Seed = "A1B2C3D4E5F6G",
                    DungeonLevel = 5,
                }
            )
        );
        var options = Options.Create(new DungeonGrpcClientOptions { TimeoutSeconds = 5 });
        var dungeonClient = new DungeonGrpcClient(client.Object, options);

        DungeonRun run = await dungeonClient.StartRunAsync(
            new DungeonRunStart(
                commandId,
                sessionId,
                RequestedByPlayerId: secondPlayerId,
                CreatorPlayerId: secondPlayerId,
                [
                    new DungeonParticipant(firstHeroId, firstPlayerId),
                    new DungeonParticipant(secondHeroId, secondPlayerId),
                ],
                5,
                seed,
                [
                    new DungeonHeroSnapshot(secondHeroId, "warrior", 5, 6),
                    new DungeonHeroSnapshot(firstHeroId, "mage", 3, 8),
                ],
                groupId
            ),
            TestContext.Current.CancellationToken
        );

        run.Should().Be(new DungeonRun(runId, "A1B2C3D4E5F6G", 5));
        var wire = (CreateDungeonRunRequest)client.Invocations.Single().Arguments[0]!;
        var fields = CreateRunFields.Parser.ParseFrom(wire.ToByteArray());
        fields.Origin.Should().Be("matchmaking");
        fields.MatchmakingGroupId.Should().Be(groupId.ToString("D"));
        var hero = RunMemberFields.Parser.ParseFrom(wire.Participants[0].ToByteArray());
        hero.ClassCode.Should().Be("mage");
        hero.DungeonLevelAtStart.Should().Be(3);
        hero.HeroLevelAtStart.Should().Be(8);
        client.Verify(
            service =>
                service.CreateDungeonRunAsync(
                    It.Is<CreateDungeonRunRequest>(request =>
                        request.CommandId == commandId.ToString()
                        && request.GameSessionId == sessionId.ToString()
                        && request.RequestedByPlayerId == secondPlayerId.ToString()
                        && request.CreatorPlayerId == secondPlayerId.ToString()
                        && request.Seed == seed
                        && request.DungeonLevel == 5
                        && request.Participants.Count == 2
                        && request.Participants[0].HeroId == firstHeroId.ToString()
                        && request.Participants[0].PlayerId == firstPlayerId.ToString()
                        && request.Participants[1].HeroId == secondHeroId.ToString()
                        && request.Participants[1].PlayerId == secondPlayerId.ToString()
                    ),
                    It.Is<CallOptions>(callOptions =>
                        callOptions.CancellationToken == TestContext.Current.CancellationToken
                        && callOptions.Deadline.HasValue
                    )
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task StartRunAsync_KeepsRequesterAndCreatorDistinct()
    {
        DungeonRunStart start = SoloStart(1) with { RequestedByPlayerId = Guid.NewGuid() };
        var client = CreateClient(
            CreateCall(new CreateDungeonRunResponse { RunId = start.CommandId.ToString() })
        );
        var dungeonClient = new DungeonGrpcClient(
            client.Object,
            Options.Create(new DungeonGrpcClientOptions())
        );

        await dungeonClient.StartRunAsync(start, TestContext.Current.CancellationToken);

        client.Verify(
            service =>
                service.CreateDungeonRunAsync(
                    It.Is<CreateDungeonRunRequest>(request =>
                        request.RequestedByPlayerId == start.RequestedByPlayerId.ToString()
                        && request.CreatorPlayerId == start.CreatorPlayerId.ToString()
                    ),
                    It.IsAny<CallOptions>()
                ),
            Times.Once
        );
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData(3, 3)]
    public async Task StartRunAsync_RetryUsesStoredOrLegacyLevel(int? returned, int expected)
    {
        CreateDungeonRunResponse response = new()
        {
            RunId = Guid.NewGuid().ToString(),
            Seed = "A1B2C3D4E5F6G",
        };
        if (returned.HasValue)
            response.DungeonLevel = returned.Value;
        var client = CreateClient(CreateCall(response));
        var dungeonClient = new DungeonGrpcClient(
            client.Object,
            Options.Create(new DungeonGrpcClientOptions())
        );

        DungeonRun run = await dungeonClient.StartRunAsync(
            SoloStart(5),
            TestContext.Current.CancellationToken
        );

        run.DungeonLevel.Should().Be(expected);
    }

    [Fact]
    public async Task StartRunAsync_WhenDungeonDeadlineExpires_ThrowsTimeoutException()
    {
        var client = CreateClient(
            CreateCall<CreateDungeonRunResponse>(
                Task.FromException<CreateDungeonRunResponse>(
                    new RpcException(new Status(StatusCode.DeadlineExceeded, "deadline"))
                )
            )
        );
        var dungeonClient = new DungeonGrpcClient(
            client.Object,
            Options.Create(new DungeonGrpcClientOptions())
        );

        Func<Task> action = () =>
            dungeonClient.StartRunAsync(
                SoloStart(1),
                cancellationToken: TestContext.Current.CancellationToken
            );

        await action
            .Should()
            .ThrowAsync<TimeoutException>()
            .WithMessage("Dungeon did not respond before the configured deadline.");
    }

    [Fact]
    public async Task StartRunAsync_WhenDungeonIsUnavailable_ThrowsHttpRequestException()
    {
        var client = CreateClient(
            CreateCall<CreateDungeonRunResponse>(
                Task.FromException<CreateDungeonRunResponse>(
                    new RpcException(new Status(StatusCode.Unavailable, "unavailable"))
                )
            )
        );
        var dungeonClient = new DungeonGrpcClient(
            client.Object,
            Options.Create(new DungeonGrpcClientOptions())
        );

        Func<Task> action = () =>
            dungeonClient.StartRunAsync(
                SoloStart(1),
                cancellationToken: TestContext.Current.CancellationToken
            );

        await action
            .Should()
            .ThrowAsync<HttpRequestException>()
            .WithMessage("Dungeon is unavailable.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LeaveRunAsync_ReadsOptionalPersistedTime(bool persisted)
    {
        var time = DateTimeOffset.UtcNow;
        var response = new LeaveDungeonRunResponse { Left = true };
        if (persisted)
        {
            var fields = new LeaveRunFields
            {
                EffectiveAt = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTimeOffset(time),
            };
            response.MergeFrom(fields.ToByteArray());
        }
        var client = new Mock<DungeonRunService.DungeonRunServiceClient>(Mock.Of<CallInvoker>());
        client
            .Setup(service =>
                service.LeaveDungeonRunAsync(
                    It.IsAny<LeaveDungeonRunRequest>(),
                    It.IsAny<CallOptions>()
                )
            )
            .Returns(CreateCall(Task.FromResult(response)));
        var gateway = new DungeonGrpcClient(
            client.Object,
            Options.Create(new DungeonGrpcClientOptions())
        );

        var result = await gateway.LeaveRunAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            TestContext.Current.CancellationToken
        );
        result.Should().Be(new DungeonDeparture(true, persisted ? time : null));
    }

    [Fact]
    public void AddGrpcConfiguration_RegistersTheDungeonClient()
    {
        ServiceProvider provider = new ServiceCollection()
            .AddGrpcConfiguration(
                Configuration([
                    new KeyValuePair<string, string?>(
                        "Grpc:Dungeon:Address",
                        "http://dungeon:8081"
                    ),
                    new KeyValuePair<string, string?>("Grpc:Dungeon:TimeoutSeconds", "7"),
                ])
            )
            .BuildServiceProvider();

        provider.GetRequiredService<IDungeonClient>().Should().BeOfType<DungeonGrpcClient>();
        provider
            .GetRequiredService<IOptions<DungeonGrpcClientOptions>>()
            .Value.Should()
            .BeEquivalentTo(
                new DungeonGrpcClientOptions { Address = "http://dungeon:8081", TimeoutSeconds = 7 }
            );
    }

    [Theory]
    [InlineData("not-a-uri", "5")]
    [InlineData("http://dungeon:8081", "0")]
    public void AddGrpcConfiguration_WhenOptionsAreInvalid_Throws(
        string address,
        string timeoutSeconds
    )
    {
        Action action = () =>
            new ServiceCollection().AddGrpcConfiguration(
                Configuration([
                    new KeyValuePair<string, string?>("Grpc:Dungeon:Address", address),
                    new KeyValuePair<string, string?>(
                        "Grpc:Dungeon:TimeoutSeconds",
                        timeoutSeconds
                    ),
                ])
            );

        action.Should().Throw<InvalidOperationException>();
    }

    private static DungeonRunStart SoloStart(int dungeonLevel)
    {
        Guid playerId = Guid.NewGuid();
        return new DungeonRunStart(
            Guid.NewGuid(),
            Guid.NewGuid(),
            playerId,
            playerId,
            [new DungeonParticipant(Guid.NewGuid(), playerId)],
            dungeonLevel,
            null
        );
    }

    private static Mock<DungeonRunService.DungeonRunServiceClient> CreateClient(
        AsyncUnaryCall<CreateDungeonRunResponse> call
    )
    {
        var client = new Mock<DungeonRunService.DungeonRunServiceClient>(Mock.Of<CallInvoker>());
        client
            .Setup(service =>
                service.CreateDungeonRunAsync(
                    It.IsAny<CreateDungeonRunRequest>(),
                    It.IsAny<CallOptions>()
                )
            )
            .Returns(call);
        return client;
    }

    private static AsyncUnaryCall<TResponse> CreateCall<TResponse>(Task<TResponse> response) =>
        new(
            response,
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => new Metadata(),
            () => { }
        );

    private static AsyncUnaryCall<CreateDungeonRunResponse> CreateCall(
        CreateDungeonRunResponse response
    ) => CreateCall(Task.FromResult(response));

    private static IConfiguration Configuration(
        IEnumerable<KeyValuePair<string, string?>> settings
    ) => new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
}
