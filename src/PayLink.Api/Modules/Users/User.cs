namespace PayLink.Api.Modules.Users;

public enum UserRole
{
    Customer = 1,
    Agent = 2,
    Admin = 3,
    Support = 4,
    Operations = 5
}

public enum VerificationLevel
{
    Basic = 1,
    Verified = 2
}

public class User
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Name { get; private set; } = string.Empty;
    public UserRole Role { get; private set; } = UserRole.Customer;
    public VerificationLevel VerificationLevel { get; private set; } = VerificationLevel.Basic;
    public bool IsBlocked { get; private set; }
    public DateTime? BlockedUntil { get; private set; }

    private User() { } // EF Core

    public User(string name, UserRole role = UserRole.Customer)
    {
        Name = name;
        Role = role;
    }

    public void Block(DateTime? until = null)
    {
        IsBlocked = true;
        BlockedUntil = until;
    }

    public void Unblock()
    {
        IsBlocked = false;
        BlockedUntil = null;
    }
}