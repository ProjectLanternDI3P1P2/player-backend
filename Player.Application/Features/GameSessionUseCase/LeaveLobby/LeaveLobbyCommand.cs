using FluentValidation;
using Player.Application.Abstractions;

namespace Player.Application.Features.GameSessionUseCase.LeaveLobby;

public sealed record LeaveLobbyCommand(Guid PlayerId, Guid SessionId, Guid IdempotencyKey)
    : ICommand<GameSessionSnapshot>;

public sealed class LeaveLobbyCommandValidator : AbstractValidator<LeaveLobbyCommand>
{
    public LeaveLobbyCommandValidator()
    {
        RuleFor(x => x.PlayerId).NotEmpty();
        RuleFor(x => x.SessionId).NotEmpty();
        RuleFor(x => x.IdempotencyKey).NotEmpty();
    }
}
