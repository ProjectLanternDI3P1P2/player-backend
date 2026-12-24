using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Player.Application.Messaging;
using Player.Domain.Entities;
using RabbitMQ.Client;

namespace Player.Infrastructure.Messaging;

/// <summary>RabbitMQ adapter for the broker-independent message publisher seam.</summary>
public sealed class RabbitMqMessagePublisher(
    IOptions<RabbitMqOptions> options,
    ILogger<RabbitMqMessagePublisher> logger
) : IMessagePublisher
{
    private static readonly TimeSpan PublishTimeout = TimeSpan.FromSeconds(15);

    public async Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        using var publishTimeout = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        publishTimeout.CancelAfter(PublishTimeout);
        CancellationToken publishToken = publishTimeout.Token;
        RabbitMqOptions settings = options.Value;
        ConnectionFactory factory = new()
        {
            HostName = settings.HostName,
            Port = settings.Port,
            VirtualHost = settings.VirtualHost,
            UserName = settings.UserName,
            Password = settings.Password,
            AutomaticRecoveryEnabled = false,
            RequestedConnectionTimeout = PublishTimeout,
            HandshakeContinuationTimeout = PublishTimeout,
            ContinuationTimeout = PublishTimeout,
        };

        await using IConnection connection = await factory.CreateConnectionAsync(publishToken);
        await using IChannel channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true
            ),
            cancellationToken: publishToken
        );
        await channel.ExchangeDeclareAsync(
            settings.ExchangeName,
            ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: publishToken
        );

        BasicProperties properties = new()
        {
            Persistent = true,
            ContentType = "application/x-protobuf",
            MessageId = message.MessageId.ToString("D"),
        };

        await channel.BasicPublishAsync(
            settings.ExchangeName,
            message.RoutingKey,
            mandatory: true,
            basicProperties: properties,
            body: message.Body,
            cancellationToken: publishToken
        );

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Confirmed publication of {RoutingKey} with message {MessageId} and transaction {TransactionId}",
                message.RoutingKey,
                message.MessageId,
                message.TransactionId
            );
        }
    }
}
