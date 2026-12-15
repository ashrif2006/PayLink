using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.Api.Modules.Payments;

namespace PayLink.Api.Modules.Wallet;

public class LedgerEntryConfiguration : IEntityTypeConfiguration<LedgerEntry>
{
    public void Configure(EntityTypeBuilder<LedgerEntry> b)
    {
        b.ToTable("LedgerEntries");
        b.HasKey(x => x.Id);
        b.Property(x => x.EntryType).HasConversion<int>().IsRequired();
        b.Property(x => x.Amount).HasPrecision(12, 2).IsRequired();
        b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        b.Property(x => x.Reference).HasMaxLength(200);
        b.Property(x => x.CreatedAt).IsRequired();

        b.HasIndex(x => new { x.WalletId, x.CreatedAt });
        b.HasIndex(x => x.PaymentId);

        // The only foreign key that crosses a module boundary: a wallet entry points at the
        // payment that caused it. Wallet code must not read the Payments table itself.
        b.HasOne<Payment>()
         .WithMany()
         .HasForeignKey(x => x.PaymentId)
         .OnDelete(DeleteBehavior.Restrict);
    }
}
