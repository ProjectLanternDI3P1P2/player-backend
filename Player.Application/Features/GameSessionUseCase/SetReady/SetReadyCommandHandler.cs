using MediatR;
using Player.Domain.Entities;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.GameSessionUseCase.SetReady;

public sealed class SetReadyCommandHandler(IGameSessionRepository repository, IClock clock)
    : IRequestHandler<SetReadyCommand, GameSessionSnapshot>
{
    private const string Scope = "game-session.set-ready";

    public async Task<GameSessionSnapshot> Handle(
        SetReadyCommand request,
        CancellationToken cancellationToken
    )
    {
        string fingerprint = LobbyRules.Fingerprint($"{request.SessionId:N}:{request.Ready}");
        LobbyCommandPreparation preparation = await LobbyCommandPreparation.CreateAsync(
            repository,
            new LobbyCommandRequest(
                request.IdempotencyKey,
                request.PlayerId,
                request.SessionId,
                Scope,
                fingerprint,
                "You are not in this lobby.",
                "The roster is locked after the run starts."
            ),
            cancellationToken,
            ownerOnly: false
        );
        if (preparation.ExistingSnapshot is not null)
            return preparation.ExistingSnapshot;
        GameSession session = preparation.Lobby!;

        LobbyRules.PresentMemberOf(session, request.PlayerId)!.IsReady = request.Ready;
        repository.AddIdempotencyKey(
            LobbyRules.Key(
                request.IdempotencyKey,
                request.PlayerId,
                Scope,
                fingerprint,
                session.Id,
                clock.UtcNow
            )
        );
        return GameSessionSnapshot.From(session);
    }
}
