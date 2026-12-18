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
        b.Property(x => x.EntityType).HasColumnName("TargetType").HasMaxLength(50);
        b.Property(x => x.EntityId).HasColumnName("TargetId");
        b.Property(x => x.ContextInformation).HasMaxLength(2000);
        b.Property(x => x.SourceType).HasMaxLength(50);
        b.Property(x => x.SourceRecordId);
        b.Property(x => x.CreatedAt).IsRequired();

        b.HasIndex(x => new { x.EntityType, x.EntityId });
        b.HasIndex(x => new { x.ActorId, x.CreatedAt });
        b.HasIndex(x => new { x.SourceType, x.SourceRecordId })
         .IsUnique()
         .HasFilter("[SourceRecordId] IS NOT NULL");

        b.HasOne<User>()
         .WithMany()
         .HasForeignKey(x => x.ActorId)
         .OnDelete(DeleteBehavior.Restrict);
    }
}
