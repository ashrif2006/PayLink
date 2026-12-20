using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.Api.Modules.Users;

namespace PayLink.Api.Modules.Payments;

public class PaymentDisputeConfiguration : IEntityTypeConfiguration<PaymentDispute>
{
    public void Configure(EntityTypeBuilder<PaymentDispute> b)
    {
        b.ToTable("PaymentDisputes");
        b.HasKey(x => x.Id);
        b.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        b.Property(x => x.Resolution).HasMaxLength(500);
        b.Property(x => x.Status).HasConversion<int>().IsRequired();
        b.Property(x => x.OpenedAt).IsRequired();

        b.HasIndex(x => x.PaymentId);
        b.HasIndex(x => x.Status);

        b.HasOne<Payment>()
         .WithMany()
         .HasForeignKey(x => x.PaymentId)
         .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<User>()
         .WithMany()
         .HasForeignKey(x => x.OpenedByUserId)
         .OnDelete(DeleteBehavior.Restrict);
    }
}
