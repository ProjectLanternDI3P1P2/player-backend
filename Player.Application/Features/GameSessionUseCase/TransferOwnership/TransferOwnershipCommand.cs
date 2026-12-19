using FluentValidation;
using Player.Application.Abstractions;

namespace Player.Application.Features.GameSessionUseCase.TransferOwnership;

public sealed record TransferOwnershipCommand(
    Guid PlayerId,
    Guid SessionId,
    Guid NewOwnerPlayerId,
    Guid IdempotencyKey
) : ICommand<GameSessionSnapshot>;

public sealed class TransferOwnershipCommandValidator : AbstractValidator<TransferOwnershipCommand>
{
    public TransferOwnershipCommandValidator()
    {
        RuleFor(x => x.PlayerId).NotEmpty();
        RuleFor(x => x.SessionId).NotEmpty();
        RuleFor(x => x.NewOwnerPlayerId).NotEmpty();
        RuleFor(x => x.IdempotencyKey).NotEmpty();
    }
}
