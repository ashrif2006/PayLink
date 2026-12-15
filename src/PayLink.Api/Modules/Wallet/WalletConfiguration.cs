using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.Api.Modules.Users;

namespace PayLink.Api.Modules.Wallet;

public class WalletConfiguration : IEntityTypeConfiguration<Wallet>
{
    public void Configure(EntityTypeBuilder<Wallet> b)
    {
        b.ToTable("Wallets");
        b.HasKey(x => x.Id);
        b.Property(x => x.UserId).IsRequired();
        b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        b.Property(x => x.CreatedAt).IsRequired();

        // Concurrency control for hold/capture (ADR-003, NFR 4.1): SQL Server rowversion.
        b.Property(x => x.RowVersion).IsRowVersion();

        b.HasIndex(x => x.UserId).IsUnique();

        b.HasOne<User>()
         .WithMany()
         .HasForeignKey(x => x.UserId)
         .OnDelete(DeleteBehavior.Restrict);

        b.HasMany(x => x.Entries)
         .WithOne()
         .HasForeignKey(e => e.WalletId)
         .OnDelete(DeleteBehavior.Cascade);

        b.Navigation(x => x.Entries)
         .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
