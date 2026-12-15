using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PayLink.Api.Modules.Payments;

public class PaymentEventConfiguration : IEntityTypeConfiguration<PaymentEvent>
{
    public void Configure(EntityTypeBuilder<PaymentEvent> b)
    {
        b.ToTable("PaymentEvents");
        b.HasKey(x => x.Id);
        b.Property(x => x.FromStatus).HasConversion<int>();
        b.Property(x => x.ToStatus).HasConversion<int>().IsRequired();
        b.Property(x => x.Reason).HasMaxLength(500);
        b.Property(x => x.CreatedAt).IsRequired();

        b.HasIndex(x => new { x.PaymentId, x.CreatedAt });

        b.HasOne<Payment>()
         .WithMany()
         .HasForeignKey(x => x.PaymentId)
         .OnDelete(DeleteBehavior.Cascade);
    }
}
