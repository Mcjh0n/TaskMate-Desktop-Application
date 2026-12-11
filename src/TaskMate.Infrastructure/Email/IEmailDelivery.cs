namespace TaskMate.Infrastructure.Email;

public interface IEmailDelivery
{
    Task SendVerificationCodeAsync(string recipient, string code, CancellationToken cancellationToken);
}
