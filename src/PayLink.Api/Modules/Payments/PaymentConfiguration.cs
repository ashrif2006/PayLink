using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.Api.Modules.Billers;
using PayLink.Api.Modules.Users;

namespace PayLink.Api.Modules.Payments;

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> b)
    {
        b.ToTable("Payments");
        b.HasKey(x => x.Id);

        b.Property(x => x.IdempotencyKey).HasMaxLength(100).IsRequired();
        b.Property(x => x.RequestHash).HasMaxLength(128).IsRequired();
        b.Property(x => x.BillerReference).HasMaxLength(200);
        b.Property(x => x.Amount).HasPrecision(12, 2).IsRequired();
        b.Property(x => x.Fee).HasPrecision(12, 2).IsRequired();
        b.Property(x => x.TotalAmount).HasPrecision(12, 2).IsRequired();
        b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        b.Property(x => x.Status).HasConversion<int>().IsRequired();
        b.Property(x => x.RejectReason).HasMaxLength(500);
        b.Property(x => x.CreatedAt).IsRequired();
        b.Property(x => x.RowVersion).IsRowVersion();

        // US-10: idempotency keys are unique within the initiating user's scope.
        b.HasIndex(x => new { x.InitiatedByUserId, x.IdempotencyKey }).IsUnique();

        // US-18 daily limit and US-19 velocity check read payments by user and time.
        b.HasIndex(x => new { x.InitiatedByUserId, x.CreatedAt });

        b.HasOne<User>()
         .WithMany()
         .HasForeignKey(x => x.InitiatedByUserId)
         .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<User>()
         .WithMany()
         .HasForeignKey(x => x.AgentId)
         .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<PayLink.Api.Modules.Wallet.Wallet>()
         .WithMany()
         .HasForeignKey(x => x.WalletId)
         .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<BillerService>()
         .WithMany()
         .HasForeignKey(x => x.BillerServiceId)
         .OnDelete(DeleteBehavior.Restrict);
    }
}
