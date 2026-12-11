using Microsoft.EntityFrameworkCore;
using TaskMate.Domain.Access;
using TaskMate.Infrastructure.Persistence;

namespace TaskMate.Infrastructure.Identity;

public sealed class TaskMateAdministratorProvisioner(TaskMateDbContext db)
{
    public async Task<bool> GrantByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = email.Trim();
        var user = await db.Users.SingleOrDefaultAsync(
            item => item.Email != null && item.Email.ToLower() == normalizedEmail.ToLower(),
            cancellationToken);
        if (user is null)
            throw new InvalidOperationException("No account was found for that email address.");
        if (user.VerificationStatus != VerificationStatus.Verified)
            throw new InvalidOperationException("Verify the account before granting administrator access.");
        if (user.IsAdministrator)
            return false;

        user.GrantAdministrator();
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
