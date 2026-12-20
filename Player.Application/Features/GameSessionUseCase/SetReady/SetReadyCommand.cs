using FluentValidation;
using Player.Application.Abstractions;

namespace Player.Application.Features.GameSessionUseCase.SetReady;

public sealed record SetReadyCommand(Guid PlayerId, Guid SessionId, bool Ready, Guid IdempotencyKey)
    : ICommand<GameSessionSnapshot>;

public sealed class SetReadyCommandValidator : AbstractValidator<SetReadyCommand>
{
    public SetReadyCommandValidator()
    {
        RuleFor(x => x.PlayerId).NotEmpty();
        RuleFor(x => x.SessionId).NotEmpty();
        RuleFor(x => x.IdempotencyKey).NotEmpty();
    }
}
