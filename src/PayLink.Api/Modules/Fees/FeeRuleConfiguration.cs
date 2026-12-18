using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PayLink.Api.Modules.Billers;

namespace PayLink.Api.Modules.Fees;

public class FeeRuleConfiguration : IEntityTypeConfiguration<FeeRule>
{
    public void Configure(EntityTypeBuilder<FeeRule> b)
    {
        b.ToTable("FeeRules");
        b.HasKey(x => x.Id);
        b.Property(x => x.RuleType).HasMaxLength(20).IsRequired();
        b.Property(x => x.Config).HasColumnType("nvarchar(max)").IsRequired();

        // One rule per biller service, keyed the way US-16 defines fees (per service type).
        b.HasIndex(x => x.BillerServiceId).IsUnique();

        b.HasOne<BillerService>()
         .WithMany()
         .HasForeignKey(x => x.BillerServiceId)
         .OnDelete(DeleteBehavior.Restrict);

        // US-16: Electricity 2.50, Water 2.50, Mobile Top-Up 1.5% with a 1 EGP minimum,
        // Internet tiered 2 or 4 EGP.
        b.HasData(
            new
            {
                Id = Guid.Parse("30000000-0000-0000-0000-000000000001"),
                BillerServiceId = Guid.Parse("20000000-0000-0000-0000-000000000001"),
                RuleType = "Fixed",
                Config = "{\"amount\":2.50}"
            },
            new
            {
                Id = Guid.Parse("30000000-0000-0000-0000-000000000002"),
                BillerServiceId = Guid.Parse("20000000-0000-0000-0000-000000000002"),
                RuleType = "Fixed",
                Config = "{\"amount\":2.50}"
            },
            new
            {
                Id = Guid.Parse("30000000-0000-0000-0000-000000000003"),
                BillerServiceId = Guid.Parse("20000000-0000-0000-0000-000000000003"),
                RuleType = "Percentage",
                Config = "{\"percentage\":0.015,\"minFee\":1.00}"
            },
            new
            {
                Id = Guid.Parse("30000000-0000-0000-0000-000000000004"),
                BillerServiceId = Guid.Parse("20000000-0000-0000-0000-000000000004"),
                RuleType = "Tiered",
                Config = "{\"tiers\":[{\"upTo\":200,\"fee\":2.00},{\"upTo\":null,\"fee\":4.00}]}"
            });
    }
}
 