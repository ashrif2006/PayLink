using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.Api.Modules.Payments;

namespace PayLink.Api.Modules.Notifications;

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> b)
    {
        b.ToTable("Notifications");
        b.HasKey(x => x.Id);
        b.Property(x => x.Channel).HasConversion<int>().IsRequired();
        b.Property(x => x.Status).HasConversion<int>().IsRequired();
        b.Property(x => x.RetryCount).IsRequired();
        b.Property(x => x.Message).HasMaxLength(500);
        b.Property(x => x.LastError).HasMaxLength(500);
        b.Property(x => x.CreatedAt).IsRequired();

        b.HasIndex(x => new { x.PaymentId, x.Channel });
        b.HasIndex(x => new { x.Status, x.CreatedAt });

        b.HasOne<Payment>()
         .WithMany()
         .HasForeignKey(x => x.PaymentId)
         .OnDelete(DeleteBehavior.Restrict);
    }
}
