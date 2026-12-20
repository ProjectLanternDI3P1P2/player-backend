using FluentValidation;
using Player.Application.Abstractions;

namespace Player.Application.Features.GameSessionUseCase.JoinLobby;

/// <param name="InviteCode">The code the owner shared, as typed.</param>
public sealed record JoinLobbyCommand(
    Guid PlayerId,
    string InviteCode,
    Guid HeroId,
    Guid IdempotencyKey
) : ICommand<GameSessionSnapshot>;

public sealed class JoinLobbyCommandValidator : AbstractValidator<JoinLobbyCommand>
{
    public JoinLobbyCommandValidator()
    {
        RuleFor(x => x.PlayerId).NotEmpty();
        RuleFor(x => x.InviteCode).NotEmpty();
        RuleFor(x => x.HeroId).NotEmpty();
        RuleFor(x => x.IdempotencyKey).NotEmpty();
    }
}
