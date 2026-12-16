using System.Globalization;
using FluentAssertions;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Leaderboard.Contracts.Collection.V1;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Player.Application;
using Player.Application.Features.GameSessionUseCase;
using Player.Application.Features.GameSessionUseCase.CreateSoloLobby;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Infrastructure;
using Player.Infrastructure.Messaging;
using Player.Infrastructure.Persistence;
using RabbitMQ.Client;

namespace Player.Test.Integration.Players;

public sealed class PlayerLobbyRabbitMqIntegrationTests
{
    [Fact]
    public async Task PersistedLobbyJoin_WhenInitiallyUnroutable_IsRetriedWithTheSameProtobufBody()
    {
        string host = Environment.GetEnvironmentVariable("PLAYER_TEST_RABBITMQ_HOST") ?? "";
        Assert.SkipWhen(
            string.IsNullOrWhiteSpace(host),
            "Set PLAYER_TEST_RABBITMQ_HOST to use a test broker."
        );
        string port = Environment.GetEnvironmentVariable("PLAYER_TEST_RABBITMQ_PORT") ?? "5672";
        string user = Environment.GetEnvironmentVariable("PLAYER_TEST_RABBITMQ_USER") ?? "guest";
        string password = Environment.GetEnvironmentVariable("PLAYER_TEST_RABBITMQ_PASSWORD")
            ?? "guest";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken
        );
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        CancellationToken cancellationToken = timeout.Token;

        var clientFactory = new ConnectionFactory
        {
            HostName = host,
            Port = int.Parse(port, CultureInfo.InvariantCulture),
            UserName = user,
            Password = password,
            AutomaticRecoveryEnabled = false,
        };
        await using IConnection connection = await clientFactory.CreateConnectionAsync(
            cancellationToken
        );
        await using IChannel channel = await connection.CreateChannelAsync(
            cancellationToken: cancellationToken
        );
        string exchange = $"player.events.{Guid.NewGuid():N}";
        const string RoutingKey = "player.game-session-participant-joined.v1";
        await channel.ExchangeDeclareAsync(
            exchange,
            ExchangeType.Topic,
            durable: true,
            cancellationToken: cancellationToken
        );

        try
        {
            await using var database = await TestDatabase.CreateAsync(
                $"player_test_events_{Guid.NewGuid():N}"
            );
            HostApplicationBuilder builder = Host.CreateApplicationBuilder();
            builder.Configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = database.ConnectionString,
                    ["RabbitMq:Enabled"] = "true",
                    ["RabbitMq:HostName"] = host,
                    ["RabbitMq:Port"] = port,
                    ["RabbitMq:UserName"] = user,
                    ["RabbitMq:Password"] = password,
                    ["RabbitMq:ExchangeName"] = exchange,
                    ["RabbitMq:LevelUpQueueName"] = $"player.level-up.{Guid.NewGuid():N}",
                }
            );
            builder
                .Services.AddInfrastructureServices(builder.Configuration)
                .AddApplicationServices();
            builder.Services.AddSingleton<Serilog.ILogger>(_ =>
                new Serilog.LoggerConfiguration().CreateLogger()
            );
            using IHost player = builder.Build();
            await player.StartAsync(cancellationToken);
            Guid playerId = Guid.NewGuid();
            Guid heroId = Guid.NewGuid();
            var command = new CreateSoloLobbyCommand(playerId, heroId, null, Guid.NewGuid());
            GameSessionSnapshot session = await CreateLobbyAsync(
                player.Services,
                command,
                cancellationToken
            );

            // With no binding RabbitMQ returns the mandatory publish, so the persisted event stays pending.
            OutboxMessage pending = await WaitForOutboxAsync(
                player.Services,
                message => message.Attempts > 0,
                cancellationToken
            );
            pending.PublishedAt.Should().BeNull();

            QueueDeclareOk queue = await channel.QueueDeclareAsync(
                queue: "",
                durable: false,
                exclusive: true,
                autoDelete: true,
                cancellationToken: cancellationToken
            );
            await channel.QueueBindAsync(
                queue.QueueName,
                exchange,
                RoutingKey,
                cancellationToken: cancellationToken
            );
            BasicGetResult? receipt;
            while (
                (
                    receipt = await channel.BasicGetAsync(
                        queue.QueueName,
                        autoAck: true,
                        cancellationToken
                    )
                )
                    is null
            )
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
            }

            receipt.Exchange.Should().Be(exchange);
            receipt.RoutingKey.Should().Be(RoutingKey);
            receipt.BasicProperties.MessageId.Should().Be(pending.MessageId.ToString("D"));
            receipt.BasicProperties.ContentType.Should().Be("application/x-protobuf");
            receipt.BasicProperties.Persistent.Should().BeTrue();
            byte[] body = receipt.Body.ToArray();
            body.Should().Equal(pending.Body);
            var envelope = GameEventEnvelope.Parser.ParseFrom(body);
            GameEventContract.Validate(envelope).Should().BeEmpty();
            envelope.MessageId.Should().Be(pending.MessageId.ToString("D"));
            envelope.TransactionId.Should().Be(pending.TransactionId.ToString("D"));
            envelope.CausationId.Should().Be(command.IdempotencyKey.ToString("D"));
            envelope.ParticipantJoined.GameSessionId.Should().Be(session.SessionId.ToString("D"));
            envelope.ParticipantJoined.Actor.PlayerId.Should().Be(playerId.ToString("D"));
            envelope.ParticipantJoined.Actor.HeroId.Should().Be(heroId.ToString("D"));
            envelope.ParticipantJoined.IsCreator.Should().BeTrue();

            OutboxMessage published = await WaitForOutboxAsync(
                player.Services,
                message => message.PublishedAt is not null,
                cancellationToken
            );
            published.MessageId.Should().Be(pending.MessageId);
            published.Attempts.Should().BeGreaterThan(pending.Attempts);
            await player.StopAsync(cancellationToken);
        }
        finally
        {
            await channel.ExchangeDeleteAsync(
                exchange,
                cancellationToken: TestContext.Current.CancellationToken
            );
        }
    }

    [Fact]
    public async Task LevelUp_DuringActiveRun_RemainsOnTheHeroAfterDefeat()
    {
        string host = Environment.GetEnvironmentVariable("PLAYER_TEST_RABBITMQ_HOST") ?? "";
        Assert.SkipWhen(
            string.IsNullOrWhiteSpace(host),
            "Set PLAYER_TEST_RABBITMQ_HOST to use a test broker."
        );
        string port = Environment.GetEnvironmentVariable("PLAYER_TEST_RABBITMQ_PORT") ?? "5672";
        string user = Environment.GetEnvironmentVariable("PLAYER_TEST_RABBITMQ_USER") ?? "guest";
        string password = Environment.GetEnvironmentVariable("PLAYER_TEST_RABBITMQ_PASSWORD")
            ?? "guest";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken
        );
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        CancellationToken cancellationToken = timeout.Token;

        var clientFactory = new ConnectionFactory
        {
            HostName = host,
            Port = int.Parse(port, CultureInfo.InvariantCulture),
            UserName = user,
            Password = password,
            AutomaticRecoveryEnabled = false,
        };
        await using IConnection connection = await clientFactory.CreateConnectionAsync(
            cancellationToken
        );
        await using IChannel channel = await connection.CreateChannelAsync(
            cancellationToken: cancellationToken
        );
        string exchange = $"dungeon.events.{Guid.NewGuid():N}";
        string queue = $"player.dungeon-run-ended.{Guid.NewGuid():N}";
        string progression = $"progression.events.{Guid.NewGuid():N}";
        string levels = $"player.level-up.{Guid.NewGuid():N}";
        await channel.ExchangeDeclareAsync(
            progression,
            ExchangeType.Topic,
            durable: true,
            cancellationToken: cancellationToken
        );
        await channel.QueueDeclareAsync(
            levels,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-queue-type"] = "quorum" },
            cancellationToken: cancellationToken
        );
        await channel.QueueBindAsync(
            levels,
            progression,
            LevelUpConsumer.RoutingKey,
            cancellationToken: cancellationToken
        );
        await channel.ExchangeDeclareAsync(
            exchange,
            ExchangeType.Topic,
            durable: true,
            cancellationToken: cancellationToken
        );

        try
        {
            await using var database = await TestDatabase.CreateAsync(
                $"player_test_run_ended_{Guid.NewGuid():N}"
            );
            HostApplicationBuilder builder = Host.CreateApplicationBuilder();
            builder.Configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = database.ConnectionString,
                    ["RabbitMq:Enabled"] = "true",
                    ["RabbitMq:HostName"] = host,
                    ["RabbitMq:Port"] = port,
                    ["RabbitMq:UserName"] = user,
                    ["RabbitMq:Password"] = password,
                    ["RabbitMq:ExchangeName"] = $"player.events.{Guid.NewGuid():N}",
                    ["RabbitMq:DungeonExchangeName"] = exchange,
                    ["RabbitMq:DungeonRunEndedQueueName"] = queue,
                    ["RabbitMq:LevelUpQueueName"] = levels,
                }
            );
            builder
                .Services.AddInfrastructureServices(builder.Configuration)
                .AddApplicationServices();
            builder.Services.AddSingleton<Serilog.ILogger>(_ =>
                new Serilog.LoggerConfiguration().CreateLogger()
            );
            using IHost player = builder.Build();
            await player.StartAsync(cancellationToken);
            Guid heroId = Guid.NewGuid();
            GameSessionSnapshot lobby = await CreateLobbyAsync(
                player.Services,
                new CreateSoloLobbyCommand(Guid.NewGuid(), heroId, null, Guid.NewGuid()),
                cancellationToken
            );
            Guid runId = Guid.NewGuid();
            await StartRunAsync(player.Services, lobby.SessionId, runId, cancellationToken);

            await WaitForConsumerAsync(connection, levels, cancellationToken);
            var levelUp = new GameEventEnvelope
            {
                EnvelopeVersion = 1,
                MessageId = Guid.NewGuid().ToString("D"),
                TransactionId = Guid.NewGuid().ToString("D"),
                ProducerSquad = ProducerSquad.Progression,
                EventType = "progression.level-up",
                EventVersion = 1,
                OccurredAt = Timestamp.FromDateTimeOffset(DateTimeOffset.UtcNow),
                LevelUp = new LevelUp
                {
                    XpAwardId = Guid.NewGuid().ToString("D"),
                    Actor = new Actor
                    {
                        HeroId = heroId.ToString("D"),
                        PlayerId = lobby.CreatorPlayerId.ToString("D"),
                    },
                    PreviousLevel = 1,
                    NewLevel = 4,
                },
            };
            await channel.BasicPublishAsync(
                progression,
                LevelUpConsumer.RoutingKey,
                levelUp.ToByteArray(),
                cancellationToken
            );
            GameSession active = await WaitForSessionAsync(
                player.Services,
                lobby.SessionId,
                session => session.Members.Single().Hero.Level == 4,
                cancellationToken
            );
            active.Status.Should().Be(GameSessionStatus.Active);

            await WaitForConsumerAsync(connection, queue, cancellationToken);
            await channel.BasicPublishAsync(
                exchange,
                DungeonRunEndedConsumer.RoutingKey,
                RunEnded(lobby.SessionId, runId, heroId).ToByteArray(),
                cancellationToken
            );

            GameSession closed = await WaitForSessionAsync(
                player.Services,
                lobby.SessionId,
                session => session.EndedAt is not null,
                cancellationToken
            );
            closed.Status.Should().Be(GameSessionStatus.Defeated);
            closed.Members.Single().Hero.Level.Should().Be(4);
            closed.Members.Single().Hero.DungeonLevel.Should().Be(1);
            closed.TerminationReason.Should().Be("Defeat");
            closed
                .Members.Should()
                .OnlyContain(member => member.MemberStatus == GameSessionMemberStatus.Left);
            await player.StopAsync(cancellationToken);
        }
        finally
        {
            await channel.QueueDeleteAsync(
                levels,
                cancellationToken: TestContext.Current.CancellationToken
            );
            await channel.ExchangeDeleteAsync(
                progression,
                cancellationToken: TestContext.Current.CancellationToken
            );
            await channel.QueueDeleteAsync(
                queue,
                cancellationToken: TestContext.Current.CancellationToken
            );
            await channel.ExchangeDeleteAsync(
                exchange,
                cancellationToken: TestContext.Current.CancellationToken
            );
        }
    }

    /// <summary>Player consumes once its queue is declared and bound.</summary>
    private static async Task WaitForConsumerAsync(
        IConnection connection,
        string queue,
        CancellationToken cancellationToken
    )
    {
        while (true)
        {
            // A passive declaration of a missing queue closes its channel: probe on a new one.
            await using IChannel probe = await connection.CreateChannelAsync(
                cancellationToken: cancellationToken
            );
            try
            {
                QueueDeclareOk declared = await probe.QueueDeclarePassiveAsync(
                    queue,
                    cancellationToken
                );
                if (declared.ConsumerCount > 0)
                    return;
            }
            catch (RabbitMQ.Client.Exceptions.OperationInterruptedException) { }

            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
        }
    }

    private static GameEventEnvelope RunEnded(Guid sessionId, Guid runId, Guid heroId) =>
        new()
        {
            EnvelopeVersion = 1,
            MessageId = Guid.NewGuid().ToString("D"),
            TransactionId = runId.ToString("D"),
            ProducerSquad = ProducerSquad.Dungeon,
            EventType = "dungeon.dungeon-run-ended",
            EventVersion = 1,
            OccurredAt = Timestamp.FromDateTimeOffset(DateTimeOffset.UtcNow),
            DungeonRunEnded = new DungeonRunEnded
            {
                DungeonId = runId.ToString("D"),
                GameSessionId = sessionId.ToString("D"),
                Outcome = RunOutcome.Lost,
                FinalFloorNumber = 1,
                Participants =
                {
                    new Actor
                    {
                        HeroId = heroId.ToString("D"),
                        PlayerId = Guid.NewGuid().ToString("D"),
                    },
                },
            },
        };

    /// <summary>What StartSession stores once Dungeon has created the run.</summary>
    private static async Task StartRunAsync(
        IServiceProvider services,
        Guid sessionId,
        Guid runId,
        CancellationToken cancellationToken
    )
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayerDbContext>();
        GameSession session = await database.GameSessions.SingleAsync(
            candidate => candidate.Id == sessionId,
            cancellationToken
        );
        session.Status = GameSessionStatus.Active;
        session.DungeonRunId = runId;
        session.StartedAt = DateTimeOffset.UtcNow;
        await database.SaveChangesAsync(cancellationToken);
    }

    private static async Task<GameSession> WaitForSessionAsync(
        IServiceProvider services,
        Guid sessionId,
        Func<GameSession, bool> condition,
        CancellationToken cancellationToken
    )
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayerDbContext>();
        while (true)
        {
            GameSession session = await database
                .GameSessions.AsNoTracking()
                .Include(candidate => candidate.Members)
                    .ThenInclude(member => member.Hero)
                .SingleAsync(candidate => candidate.Id == sessionId, cancellationToken);
            if (condition(session))
            {
                return session;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
        }
    }

    private static async Task<GameSessionSnapshot> CreateLobbyAsync(
        IServiceProvider services,
        CreateSoloLobbyCommand command,
        CancellationToken cancellationToken
    )
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayerDbContext>();
        database.Players.Add(
            new Player.Domain.Entities.Player
            {
                Id = command.PlayerId,
                DisplayName = "Lobby creator",
                AccountStatus = "Active",
                CreatedAt = DateTimeOffset.UtcNow,
            }
        );
        database.HeroClasses.Add(new HeroClass { Code = "mage", Label = "Mage" });
        database.Heroes.Add(
            new Hero
            {
                Id = command.HeroId,
                PlayerId = command.PlayerId,
                ClassCode = "mage",
                Name = "Merlin",
                Level = 1,
                CreatedAt = DateTimeOffset.UtcNow,
            }
        );
        await database.SaveChangesAsync(cancellationToken);
        return await scope
            .ServiceProvider.GetRequiredService<ISender>()
            .Send<GameSessionSnapshot>(command, cancellationToken);
    }

    private static async Task<OutboxMessage> WaitForOutboxAsync(
        IServiceProvider services,
        Func<OutboxMessage, bool> condition,
        CancellationToken cancellationToken
    )
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PlayerDbContext>();
        while (true)
        {
            OutboxMessage message = await database
                .OutboxMessages.AsNoTracking()
                .SingleAsync(cancellationToken);
            if (condition(message))
            {
                return message;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken);
        }
    }
}
