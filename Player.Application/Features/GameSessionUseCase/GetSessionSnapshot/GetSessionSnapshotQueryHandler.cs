using MediatR;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;

namespace Player.Application.Features.GameSessionUseCase.GetSessionSnapshot;

public sealed class GetSessionSnapshotQueryHandler(IGameSessionRepository repository)
    : IRequestHandler<GetSessionSnapshotQuery, GameSessionSnapshot>
{
    public async Task<GameSessionSnapshot> Handle(
        GetSessionSnapshotQuery request,
        CancellationToken cancellationToken
    )
    {
        GameSession? session = await repository.GetByIdAsync(request.SessionId, cancellationToken);
        if (session is null)
            throw new KeyNotFoundException($"Session '{request.SessionId}' was not found.");
        // Someone removed from an open lobby no longer reads it; a closed session stays readable.
        if (
            !session.Members.Any(member =>
                member.Hero.PlayerId == request.PlayerId
                && (member.IsPresent || session.Status.IsTerminal())
            )
        )
            throw new ConflictException("You are not a participant in this session.");
        return GameSessionSnapshot.From(session);
    }
}
