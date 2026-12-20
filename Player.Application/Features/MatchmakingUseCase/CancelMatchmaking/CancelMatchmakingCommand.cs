using FluentValidation;
using Player.Application.Abstractions;

namespace Player.Application.Features.MatchmakingUseCase.CancelMatchmaking;

public sealed record CancelMatchmakingCommand(Guid PlayerId) : ICommand<MatchmakingStatus>;

public sealed class CancelMatchmakingCommandValidator : AbstractValidator<CancelMatchmakingCommand>
{
    public CancelMatchmakingCommandValidator() => RuleFor(x => x.PlayerId).NotEmpty();
}
