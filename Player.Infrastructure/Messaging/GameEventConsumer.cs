using Leaderboard.Contracts.Collection.V1;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Player.Application.Abstractions;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Player.Infrastructure.Messaging;

/// <summary>Validates collection envelopes and acknowledges only after the command commits.</summary>
public abstract class GameEventConsumer(
    IServiceScopeFactory scopeFactory,
    IOptions<RabbitMqOptions> options,
    ILogger logger,
    string queueName,
    string routingKey,
    Func<ReadOnlyMemory<byte>, ICommand?> decode
) : BackgroundService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeUntilDisconnectedAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(exception, "Consuming {RoutingKey} failed", routingKey);
            }

            await Task.Delay(RetryDelay, stoppingToken);
        }
    }

    protected static GameEventEnvelope? Parse(
        ReadOnlyMemory<byte> body,
        GameEventEnvelope.PayloadOneofCase expected
    )
    {
        try
        {
            GameEventEnvelope envelope = GameEventEnvelope.Parser.ParseFrom(body.Span);
            return
                envelope.PayloadCase == expected && GameEventContract.Validate(envelope).Count == 0
                ? envelope
                : null;
        }
        catch (Google.Protobuf.InvalidProtocolBufferException)
        {
            return null;
        }
    }

    // Only the existing run-end queue requires an application-side declaration.
    protected virtual Task PrepareQueueAsync(
        IChannel channel,
        RabbitMqOptions settings,
        CancellationToken stoppingToken
    ) => Task.CompletedTask;

    private async Task ConsumeUntilDisconnectedAsync(CancellationToken stoppingToken)
    {
        RabbitMqOptions settings = options.Value;
        ConnectionFactory factory = new()
        {
            HostName = settings.HostName,
            Port = settings.Port,
            VirtualHost = settings.VirtualHost,
            UserName = settings.UserName,
            Password = settings.Password,
            // The loop above reconnects.
            AutomaticRecoveryEnabled = false,
        };

        await using IConnection connection = await factory.CreateConnectionAsync(stoppingToken);
        await using IChannel channel = await connection.CreateChannelAsync(
            cancellationToken: stoppingToken
        );
        await PrepareQueueAsync(channel, settings, stoppingToken);
        await channel.BasicQosAsync(0, 1, false, stoppingToken);

        TaskCompletionSource disconnected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        channel.ChannelShutdownAsync += (_, _) =>
        {
            disconnected.TrySetResult();
            return Task.CompletedTask;
        };

        AsyncEventingBasicConsumer consumer = new(channel);
        consumer.ReceivedAsync += (_, delivery) => HandleAsync(channel, delivery, stoppingToken);
        await channel.BasicConsumeAsync(queueName, autoAck: false, consumer, stoppingToken);
        logger.LogInformation("Consuming {RoutingKey} from {Queue}", routingKey, queueName);

        await disconnected.Task.WaitAsync(stoppingToken);
    }

    private async Task HandleAsync(
        IChannel channel,
        BasicDeliverEventArgs delivery,
        CancellationToken stoppingToken
    )
    {
        ICommand? command = delivery.RoutingKey == routingKey ? decode(delivery.Body) : null;
        if (command is null)
        {
            if (logger.IsEnabled(LogLevel.Error))
            {
                logger.LogError(
                    "Dropped invalid {RoutingKey} message {MessageId}",
                    routingKey,
                    delivery.BasicProperties.MessageId
                );
            }
            await channel.BasicNackAsync(delivery.DeliveryTag, false, false, stoppingToken);
            return;
        }

        try
        {
            await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
            await scope
                .ServiceProvider.GetRequiredService<IMediator>()
                .Send(command, stoppingToken);
            await channel.BasicAckAsync(delivery.DeliveryTag, false, stoppingToken);
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Handled {RoutingKey} message {MessageId}",
                    routingKey,
                    delivery.BasicProperties.MessageId
                );
            }
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogWarning(
                exception,
                "Will retry {RoutingKey} message {MessageId}",
                routingKey,
                delivery.BasicProperties.MessageId
            );
            // Paced so that a database outage does not spin through the redeliveries.
            await Task.Delay(RetryDelay, stoppingToken);
            await channel.BasicNackAsync(delivery.DeliveryTag, false, true, stoppingToken);
        }
    }
}
