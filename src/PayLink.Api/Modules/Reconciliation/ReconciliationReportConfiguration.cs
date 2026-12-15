using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.Api.Modules.Billers;

namespace PayLink.Api.Modules.Reconciliation;

public class ReconciliationReportConfiguration : IEntityTypeConfiguration<ReconciliationReport>
{
    public void Configure(EntityTypeBuilder<ReconciliationReport> b)
    {
        b.ToTable("ReconciliationReports");
        b.HasKey(x => x.Id);
        b.Property(x => x.SettlementDate).HasColumnType("date").IsRequired();
        b.Property(x => x.Discrepancies).HasColumnType("nvarchar(max)").IsRequired();
        b.Property(x => x.CreatedAt).IsRequired();

        // One report per biller per day: re-running reconciliation must not duplicate it.
        b.HasIndex(x => new { x.BillerId, x.SettlementDate }).IsUnique();

        b.HasOne<Biller>()
         .WithMany()
         .HasForeignKey(x => x.BillerId)
         .OnDelete(DeleteBehavior.Restrict);
    }
}
