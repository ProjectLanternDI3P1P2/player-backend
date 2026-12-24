using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Leaderboard.Contracts.Collection.V1;
using MediatR;
using Player.Application.Abstractions;
using Player.Application.Statistics;
using Player.Domain.Entities;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.PlayerUseCase.DeleteAccount;

public sealed record DeleteAccountCommand(string Subject) : ICommand;

public sealed class DeleteAccountCommandHandler(
    IAccountDeletionRepository accounts,
    IGameSessionRepository sessions,
    IMatchmakingRepository matchmaking,
    IClock clock
) : IRequestHandler<DeleteAccountCommand>
{
    public async Task Handle(DeleteAccountCommand request, CancellationToken cancellationToken)
    {
        var player = await accounts.LockOrCreateAsync(
            request.Subject,
            clock.UtcNow,
            cancellationToken
        );
        if (player.AccountStatus == DeletedAccount.Status && player.AnonymizedAt is not null)
            return;

        var heroes = await accounts.LockHeroesAsync(player.Id, cancellationToken);
        // A search starts under the hero lock. Let a worker already holding the
        // ticket finish first, then recheck for a lobby it may just have created.
        var waiting = await matchmaking.LockWaitingForCancellationAsync(
            player.Id,
            cancellationToken
        );
        if (await accounts.HasOpenSessionAsync(player.Id, cancellationToken))
            throw new ConflictException("End all open game sessions before deleting this account.");

        var now = clock.UtcNow;
        if (waiting is not null)
            matchmaking.AddOutboxMessage(StatisticsMessages.CancelledBeforeErasure(waiting, now));

        player.AccountStatus = DeletedAccount.Status;
        player.AnonymizedAt ??= now;
        player.DisplayName = DeletedAccount.AnonymousPlayerName;
        player.PublicHandle = player.Id.ToString("N");
        player.SelectedHeroId = null;
        foreach (var hero in heroes)
        {
            hero.Name = DeletedAccount.AnonymousHeroName;
            hero.IsDeleted = true;
            hero.DeletedAt ??= now;
            hero.SkinTone = HeroAppearanceCatalog.DefaultSkinTone;
            hero.HairStyle = HeroAppearanceCatalog.DefaultHairStyle;
            hero.HairColor = HeroAppearanceCatalog.DefaultHairColor;
        }
        await accounts.ClearTransientDataAsync(player.Id, cancellationToken);

        var messageId = Guid.NewGuid();
        const string eventType = "player.account-deleted";
        var envelope = new GameEventEnvelope
        {
            EnvelopeVersion = 1,
            MessageId = messageId.ToString("D"),
            TransactionId = messageId.ToString("D"),
            ProducerSquad = ProducerSquad.Player,
            EventType = eventType,
            EventVersion = 1,
            OccurredAt = Timestamp.FromDateTimeOffset(now),
            PlayerAccountDeleted = new PlayerAccountDeleted { PlayerId = player.Id.ToString("D") },
        };
        sessions.AddOutboxMessage(
            new OutboxMessage
            {
                MessageId = messageId,
                TransactionId = messageId,
                RoutingKey = $"{eventType}.v1",
                OccurredAt = now,
                Body = envelope.ToByteArray(),
            }
        );
    }
}
