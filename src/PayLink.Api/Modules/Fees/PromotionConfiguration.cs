using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.Api.Modules.Billers;

namespace PayLink.Api.Modules.Fees;

public class PromotionConfiguration : IEntityTypeConfiguration<Promotion>
{
    public void Configure(EntityTypeBuilder<Promotion> b)
    {
        b.ToTable("Promotions");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.StartDate).IsRequired();
        b.Property(x => x.EndDate).IsRequired();

        b.HasIndex(x => new { x.BillerId, x.StartDate, x.EndDate });

        b.HasOne<Biller>()
         .WithMany()
         .HasForeignKey(x => x.BillerId)
         .OnDelete(DeleteBehavior.Restrict);
    }
}
