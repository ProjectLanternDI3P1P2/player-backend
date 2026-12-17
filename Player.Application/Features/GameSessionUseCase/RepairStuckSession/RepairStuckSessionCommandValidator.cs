using FluentValidation;

namespace Player.Application.Features.GameSessionUseCase.RepairStuckSession;

public sealed class RepairStuckSessionCommandValidator
    : AbstractValidator<RepairStuckSessionCommand>
{
    public RepairStuckSessionCommandValidator()
    {
        RuleFor(x => x.SessionId).NotEmpty();
        RuleFor(x => x.OperatorUserId)
            .NotEmpty()
            .MaximumLength(RepairStuckSessionCommand.MaxOperatorUserIdLength);
        RuleFor(x => x.Reason)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage("A repair reason is required.")
            .Must(reason => reason!.Trim().Length <= RepairStuckSessionCommand.MaxReasonLength)
            .WithMessage(
                $"The repair reason must not exceed {RepairStuckSessionCommand.MaxReasonLength} characters."
            )
            .Must(reason => !reason!.Any(char.IsControl))
            .WithMessage("The repair reason must be a single line without control characters.");
    }
}
