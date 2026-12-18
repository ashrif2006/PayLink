using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Users;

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
        b.Property(x => x.AttemptStartedAt);
        b.Property(x => x.NextAttemptAt);
        b.Property(x => x.RowVersion).IsRowVersion();

        b.HasIndex(x => new { x.PaymentEventId, x.Channel })
         .IsUnique()
         .HasFilter("[PaymentEventId] IS NOT NULL");
        b.HasIndex(x => new { x.Status, x.CreatedAt });
        b.HasIndex(x => new { x.Status, x.NextAttemptAt });

        b.HasOne<Payment>()
         .WithMany()
         .HasForeignKey(x => x.PaymentId)
         .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<PaymentEvent>()
         .WithMany()
         .HasForeignKey(x => x.PaymentEventId)
         .IsRequired(false)
         .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<User>()
         .WithMany()
         .HasForeignKey(x => x.UserId)
         .OnDelete(DeleteBehavior.Restrict);
    }
}
