using FluentValidation;
using Player.Application.Abstractions;

namespace Player.Application.Features.GameSessionUseCase.KickMember;

public sealed record KickMemberCommand(
    Guid PlayerId,
    Guid SessionId,
    Guid TargetPlayerId,
    Guid IdempotencyKey
) : ICommand<GameSessionSnapshot>;

public sealed class KickMemberCommandValidator : AbstractValidator<KickMemberCommand>
{
    public KickMemberCommandValidator()
    {
        RuleFor(x => x.PlayerId).NotEmpty();
        RuleFor(x => x.SessionId).NotEmpty();
        RuleFor(x => x.TargetPlayerId).NotEmpty();
        RuleFor(x => x.IdempotencyKey).NotEmpty();
    }
}
