using FluentValidation;
using Leaderboard.Contracts.Collection.V1;
using MediatR;
using Player.Application.Abstractions;
using Player.Application.Ports;
using Player.Domain.Entities;
using Player.Domain.Enums;
using Player.Domain.Exceptions;
using Player.Domain.Repositories;
using Player.Domain.Services;

namespace Player.Application.Features.GameSessionUseCase.LeaveRun;

/// <summary>A member, not the owner, leaves a run that goes on for the others.</summary>
public sealed record LeaveRunCommand(Guid PlayerId, Guid SessionId) : ICommand<GameSessionSnapshot>;

public sealed class LeaveRunCommandValidator : AbstractValidator<LeaveRunCommand>
{
    public LeaveRunCommandValidator()
    {
        RuleFor(command => command.PlayerId).NotEmpty();
        RuleFor(command => command.SessionId).NotEmpty();
    }
}

public sealed class LeaveRunCommandHandler(
    IGameSessionRepository repository,
    IDungeonRunAbandoner dungeon,
    IClock clock
) : IRequestHandler<LeaveRunCommand, GameSessionSnapshot>
{
    public async Task<GameSessionSnapshot> Handle(
        LeaveRunCommand request,
        CancellationToken cancellationToken
    )
    {
        GameSession session = await repository.GetByIdForUpdateAsync(
            request.SessionId,
            cancellationToken
        ) ?? throw new KeyNotFoundException($"Session '{request.SessionId}' was not found.");
        if (session.OwnerPlayerId == request.PlayerId)
            throw new ConflictException("The owner abandons the run instead of leaving it.");
        if (session.Status.IsTerminal())
            return GameSessionSnapshot.From(session);

        GameSessionMember? member = LobbyRules.PresentMemberOf(session, request.PlayerId);
        if (member is null)
        {
            // A retry after leaving is accepted; a stranger learns nothing.
            return session.Members.Any(former => former.Hero.PlayerId == request.PlayerId)
                ? GameSessionSnapshot.From(session)
                : throw new KeyNotFoundException($"Session '{request.SessionId}' was not found.");
        }

        if (
            session.Status is not (GameSessionStatus.Active or GameSessionStatus.Paused)
            || session.DungeonRunId is not Guid runId
        )
            throw new ConflictException("This session has no running dungeon to leave.");

        DungeonDeparture departure = await dungeon.LeaveRunAsync(
            session.Id,
            runId,
            request.PlayerId,
            cancellationToken
        );
        if (!departure.Left)
            throw new ConflictException("The run has already ended. Its result is being recorded.");

        // Reuse the original departure on an RPC retry. Older Dungeon versions only reply left=true.
        DateTimeOffset now = departure.EffectiveAt ?? clock.UtcNow;
        LobbyRules.Leave(member, now);
        GameSessionTransition transition = GameSessionTransitions.RecordWithoutChange(
            repository,
            session,
            cause: "ParticipantLeft",
            actor: "player",
            now
        );
        repository.AddOutboxMessage(
            LobbyEventMessages.Left(
                session,
                transition,
                request.PlayerId,
                member.HeroId,
                ParticipantLeaveReason.Voluntary,
                // One departure per member and session: the same key on every attempt.
                member.HeroId
            )
        );
        return GameSessionSnapshot.From(session);
    }
}
