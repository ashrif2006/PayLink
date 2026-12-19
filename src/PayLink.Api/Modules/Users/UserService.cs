using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Api.Modules.Users;

/// <summary>The only code allowed to read or write the Users table.</summary>
public class UserService : IUserDirectory
{
    private readonly AppDbContext _db;

    public UserService(AppDbContext db) => _db = db;

    public Task<bool> ExistsAsync(Guid userId, CancellationToken ct = default)
        => userId == Guid.Empty
            ? Task.FromResult(false)
            : _db.Users.AnyAsync(u => u.Id == userId, ct);

    public async Task<UserInfo?> GetAsync(Guid userId, CancellationToken ct = default)
    {
        if (userId == Guid.Empty)
            return null;

        return await _db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new UserInfo(u.Id, u.Name, u.Role, u.VerificationLevel, u.IsBlocked, u.BlockedUntil))
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// US-01: registers a customer at BASIC verification. The 5,000 EGP daily limit follows from
    /// that level (Fraud:BasicDailyLimit in appsettings), so nothing extra is stored on the user.
    /// </summary>
    public async Task<User> RegisterAsync(string name, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("A name is required.", nameof(name));

        var trimmedName = name.Trim();

        // The Users table's only identifying column is Name (the ER diagram has no email or phone
        // column), so a second registration with the same name is the duplicate identity case.
        var normalizedName = trimmedName.ToLowerInvariant();
        var alreadyRegistered = await _db.Users.AnyAsync(u => u.Name.ToLower() == normalizedName, ct);

        if (alreadyRegistered)
            throw new DuplicateUserException(trimmedName);

        var user = new User(trimmedName, UserRole.Customer);
        _db.Users.Add(user);
        await _db.SaveChangesAsync(ct);

        return user;
    }

    public async Task BlockAsync(Guid userId, DateTime? until = null, CancellationToken ct = default)
    {
        var user = await FindTrackedAsync(userId, ct);
        user.Block(until);
        await _db.SaveChangesAsync(ct);
    }

    public async Task UnblockAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await FindTrackedAsync(userId, ct);
        user.Unblock();
        await _db.SaveChangesAsync(ct);
    }

    private async Task<User> FindTrackedAsync(Guid userId, CancellationToken ct)
        => await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
           ?? throw new KeyNotFoundException($"User '{userId}' was not found.");
}
