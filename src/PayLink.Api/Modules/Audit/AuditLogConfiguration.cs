using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.Api.Modules.Users;

namespace PayLink.Api.Modules.Audit;

public class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.ToTable("AuditLogs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Action).HasMaxLength(100).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(500);
        b.Property(x => x.TargetType).HasMaxLength(50);
        b.Property(x => x.TargetId);
        b.Property(x => x.CreatedAt).IsRequired();

        b.HasIndex(x => new { x.TargetType, x.TargetId });
        b.HasIndex(x => new { x.ActorId, x.CreatedAt });

        b.HasOne<User>()
         .WithMany()
         .HasForeignKey(x => x.ActorId)
         .OnDelete(DeleteBehavior.Restrict);
    }
}
