using FluentValidation;
using MediatR;
using Player.Application.Abstractions;
using Player.Application.Ports;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.GameSessionUseCase.AbandonSession;

public sealed record AbandonSessionCommand(Guid PlayerId, Guid SessionId)
    : ICommand<GameSessionSnapshot>;

public sealed class AbandonSessionCommandValidator : AbstractValidator<AbandonSessionCommand>
{
    public AbandonSessionCommandValidator()
    {
        RuleFor(command => command.PlayerId).NotEmpty();
        RuleFor(command => command.SessionId).NotEmpty();
    }
}

public sealed class AbandonSessionCommandHandler(
    IGameSessionRepository repository,
    IDungeonRunAbandoner dungeon,
    IClock clock
) : IRequestHandler<AbandonSessionCommand, GameSessionSnapshot>
{
    public async Task<GameSessionSnapshot> Handle(
        AbandonSessionCommand request,
        CancellationToken cancellationToken
    )
    {
        GameSession session = await repository.GetByIdForUpdateAsync(
            request.SessionId,
            cancellationToken
        ) ?? throw new KeyNotFoundException($"Session '{request.SessionId}' was not found.");
        if (session.CreatorPlayerId != request.PlayerId)
            throw new ConflictException("Only the session creator can abandon this run.");
        if (session.Status.IsTerminal())
            return GameSessionSnapshot.From(session);
        if (
            session.Status is not (GameSessionStatus.Active or GameSessionStatus.Paused)
            || session.DungeonRunId is not Guid runId
        )
            throw new ConflictException("This session has no running dungeon to abandon.");

        if (!await dungeon.AbandonRunAsync(session.Id, runId, cancellationToken))
            throw new ConflictException("The run has already ended. Its result is being recorded.");

        // The run-ended event can arrive later. Release the heroes before acknowledging Leave.
        GameSessionTermination.AbandonRun(repository, session, "player", clock.UtcNow);
        return GameSessionSnapshot.From(session);
    }
}
