namespace PayLink.Api.Modules.Users;

/// <summary>The read model other modules get from the Users module. Nothing outside this module touches the Users table.</summary>
public record UserInfo(
    Guid Id,
    string Name,
    UserRole Role,
    VerificationLevel VerificationLevel,
    bool IsBlocked,
    DateTime? BlockedUntil);

/// <summary>
/// Public interface of the Users module (ADR-003: other modules ask for user data, they never
/// read the Users table). Wallet uses it to check a user exists; Payments will use it for the
/// fraud checks and the agent commission.
/// </summary>
public interface IUserDirectory
{
    Task<bool> ExistsAsync(Guid userId, CancellationToken ct = default);

    Task<UserInfo?> GetAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Blocks an account (US-19 velocity rule, US-21 support action).</summary>
    Task BlockAsync(Guid userId, DateTime? until = null, CancellationToken ct = default);

    Task UnblockAsync(Guid userId, CancellationToken ct = default);
}

/// <summary>Thrown when a registration reuses an identity that is already taken; the API turns it into 409.</summary>
public class DuplicateUserException : Exception
{
    public DuplicateUserException(string name)
        : base($"A user named '{name}' is already registered.")
    {
        UserName = name;
    }

    public string UserName { get; }
}

/// <summary>Thrown when a user id does not exist; the API turns it into 404 (PL-10).</summary>
public class UserNotFoundException : Exception
{
    public UserNotFoundException(Guid userId)
        : base($"User '{userId}' was not found.")
    {
        UserId = userId;
    }

    public Guid UserId { get; }
}
