using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;
using TaskMate.Application.Configuration;

namespace TaskMate.Infrastructure.Email;

public sealed class SmtpEmailDelivery(IOptions<EmailDeliveryOptions> options) : IEmailDelivery
{
    public async Task SendVerificationCodeAsync(
        string recipient,
        string code,
        CancellationToken cancellationToken)
    {
        var config = options.Value;
        if (string.IsNullOrWhiteSpace(config.Host))
        {
            throw new InvalidOperationException("Email delivery is not configured on the API server.");
        }

        using var message = new MailMessage
        {
            From = new MailAddress(config.FromAddress, config.FromName),
            Subject = "Your TaskMate verification code",
            Body = $"Your TaskMate verification code is {code}. It expires in 15 minutes. If you did not request it, you can ignore this message.",
            IsBodyHtml = false,
        };
        message.To.Add(recipient);

#pragma warning disable SYSLIB0014
        using var client = new SmtpClient(config.Host, config.Port)
        {
            EnableSsl = config.EnableSsl,
            Credentials = string.IsNullOrWhiteSpace(config.Username)
                ? CredentialCache.DefaultNetworkCredentials
                : new NetworkCredential(config.Username, config.Password),
        };
        await client.SendMailAsync(message, cancellationToken);
#pragma warning restore SYSLIB0014
    }
}
