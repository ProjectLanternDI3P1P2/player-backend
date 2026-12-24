using MediatR;
using Player.Domain.Entities;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.GameSessionUseCase.TransferOwnership;

public sealed class TransferOwnershipCommandHandler(IGameSessionRepository repository, IClock clock)
    : IRequestHandler<TransferOwnershipCommand, GameSessionSnapshot>
{
    private const string Scope = "game-session.transfer-ownership";

    public async Task<GameSessionSnapshot> Handle(
        TransferOwnershipCommand request,
        CancellationToken cancellationToken
    )
    {
        string fingerprint = LobbyRules.Fingerprint(
            $"{request.SessionId:N}:{request.NewOwnerPlayerId:N}"
        );
        LobbyCommandPreparation preparation = await LobbyCommandPreparation.CreateAsync(
            repository,
            new LobbyCommandRequest(
                request.IdempotencyKey,
                request.PlayerId,
                request.SessionId,
                Scope,
                fingerprint,
                "Only the lobby owner can give the lobby away.",
                "The roster is locked after the run starts."
            ),
            cancellationToken
        );
        if (preparation.ExistingSnapshot is not null)
            return preparation.ExistingSnapshot;
        GameSession session = preparation.Lobby!;

        if (request.NewOwnerPlayerId == request.PlayerId)
            throw new ConflictException("You already own this lobby.");
        if (LobbyRules.PresentMemberOf(session, request.NewOwnerPlayerId) is null)
            throw new ConflictException("The new owner must be in the lobby.");

        DateTimeOffset now = clock.UtcNow;
        session.OwnerPlayerId = request.NewOwnerPlayerId;
        GameSessionTransitions.RecordWithoutChange(
            repository,
            session,
            cause: "OwnershipTransferred",
            actor: "player",
            now
        );
        repository.AddIdempotencyKey(
            LobbyRules.Key(
                request.IdempotencyKey,
                request.PlayerId,
                Scope,
                fingerprint,
                session.Id,
                now
            )
        );
        return GameSessionSnapshot.From(session);
    }
}
