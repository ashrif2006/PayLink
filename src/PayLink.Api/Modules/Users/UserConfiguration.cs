using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PayLink.Api.Modules.Users;

/// <summary>Mapping for the Users module's table (ADR-003: Accounts and Wallet owns USERS).</summary>
public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("Users");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Role).HasConversion<int>().IsRequired();
        b.Property(x => x.VerificationLevel).HasConversion<int>().IsRequired();
        b.Property(x => x.IsBlocked).IsRequired();
        b.Property(x => x.BlockedUntil);

        b.HasData(new
        {
            Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
            Name = "Ahmed Ashraf",
            Role = UserRole.Customer,
            VerificationLevel = VerificationLevel.Basic,
            IsBlocked = false
        });
    }
}
