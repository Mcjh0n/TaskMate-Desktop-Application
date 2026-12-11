using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaskMate.Application.Configuration;
using TaskMate.Infrastructure.Email;
using TaskMate.Infrastructure.Identity;
using TaskMate.Infrastructure.Persistence;

namespace TaskMate.Api.Services;

public sealed class EmailVerificationService(
    TaskMateDbContext db,
    IEmailDelivery emailDelivery,
    IOptions<TaskMateOptions> options)
{
    public const string AccountEmailPurpose = "account_email";
    public const string StudentInstitutionalEmailPurpose = "student_institutional_email";

    public async Task SendAsync(TaskMateUser user, string email, string purpose, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var codeHash = Hash(code);

        var previous = await db.EmailVerificationCodes
            .Where(item => item.UserId == user.Id && item.Purpose == purpose && item.UsedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var item in previous)
        {
            item.UsedAt = now;
        }

        var minutes = Math.Clamp(options.Value.StudentVerification.CodeExpiryMinutes, 1, 60);
        db.EmailVerificationCodes.Add(new EmailVerificationCode
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Purpose = purpose,
            Email = email,
            CodeHash = codeHash,
            Attempts = 0,
            ExpiresAt = now.AddMinutes(minutes),
            CreatedAt = now,
        });
        await db.SaveChangesAsync(cancellationToken);

        // The code is sent only to the recipient and is never stored or logged in plaintext.
        await emailDelivery.SendVerificationCodeAsync(email, code, cancellationToken);
    }

    public async Task<bool> VerifyAsync(
        TaskMateUser user,
        string email,
        string purpose,
        string code,
        CancellationToken cancellationToken)
    {
        var verification = await db.EmailVerificationCodes
            .Where(item => item.UserId == user.Id
                && item.Purpose == purpose
                && item.Email == email
                && item.UsedAt == null)
            .OrderByDescending(item => item.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (verification is null)
        {
            return false;
        }

        var now = DateTimeOffset.UtcNow;
        var maxAttempts = Math.Clamp(options.Value.StudentVerification.CodeMaxAttempts, 1, 10);
        if (verification.ExpiresAt <= now || verification.Attempts >= maxAttempts)
        {
            verification.UsedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            return false;
        }

        verification.Attempts++;
        var valid = FixedEquals(verification.CodeHash, Hash(code));
        if (valid)
        {
            verification.UsedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        return valid;
    }

    private static string Hash(string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));

    private static bool FixedEquals(string storedHex, string providedHex)
    {
        try
        {
            return CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(storedHex),
                Convert.FromHexString(providedHex));
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
