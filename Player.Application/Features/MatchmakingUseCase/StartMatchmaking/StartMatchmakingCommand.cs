using FluentValidation;
using Player.Application.Abstractions;

namespace Player.Application.Features.MatchmakingUseCase.StartMatchmaking;

public sealed record StartMatchmakingCommand(Guid PlayerId, Guid HeroId)
    : ICommand<MatchmakingStatus>;

public sealed class StartMatchmakingCommandValidator : AbstractValidator<StartMatchmakingCommand>
{
    public StartMatchmakingCommandValidator()
    {
        RuleFor(x => x.PlayerId).NotEmpty();
        RuleFor(x => x.HeroId).NotEmpty();
    }
}
