namespace Player.Application.Features.PlayerUseCase.DeleteAccount;

public interface IAccountIdentityDeletion
{
    bool IsConfigured { get; }
    Task CompleteAsync(string subject, CancellationToken token);
}
