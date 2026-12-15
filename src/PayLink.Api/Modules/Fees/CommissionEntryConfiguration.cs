using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Users;

namespace PayLink.Api.Modules.Fees;

public class CommissionEntryConfiguration : IEntityTypeConfiguration<CommissionEntry>
{
    public void Configure(EntityTypeBuilder<CommissionEntry> b)
    {
        b.ToTable("CommissionEntries");
        b.HasKey(x => x.Id);
        b.Property(x => x.CommissionAmount).HasPrecision(12, 2).IsRequired();
        b.Property(x => x.Status).HasConversion<int>().IsRequired();
        b.Property(x => x.CreatedAt).IsRequired();

        b.HasIndex(x => x.PaymentId);
        b.HasIndex(x => x.AgentId);

        b.HasOne<Payment>()
         .WithMany()
         .HasForeignKey(x => x.PaymentId)
         .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<User>()
         .WithMany()
         .HasForeignKey(x => x.AgentId)
         .OnDelete(DeleteBehavior.Restrict);
    }
}
