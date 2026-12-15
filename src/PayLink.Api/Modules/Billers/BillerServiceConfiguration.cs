using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PayLink.Api.Modules.Billers;

public class BillerServiceConfiguration : IEntityTypeConfiguration<BillerService>
{
    public void Configure(EntityTypeBuilder<BillerService> b)
    {
        b.ToTable("BillerServices");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.RequiredFields).HasColumnType("nvarchar(max)").IsRequired();
        b.Property(x => x.MinAmount).HasPrecision(12, 2).IsRequired();
        b.Property(x => x.MaxAmount).HasPrecision(12, 2).IsRequired();

        b.HasIndex(x => new { x.BillerId, x.Name }).IsUnique();

        // Amount limits are the per-payment limits from US-18 (5 EGP minimum, 10,000 EGP maximum).
        b.HasData(
            new { Id = Guid.Parse("20000000-0000-0000-0000-000000000001"), BillerId = Guid.Parse("10000000-0000-0000-0000-000000000001"), Name = "Electricity", RequiredFields = "[\"accountNumber\"]", MinAmount = 5m, MaxAmount = 10000m },
            new { Id = Guid.Parse("20000000-0000-0000-0000-000000000002"), BillerId = Guid.Parse("10000000-0000-0000-0000-000000000002"), Name = "Water", RequiredFields = "[\"accountNumber\"]", MinAmount = 5m, MaxAmount = 10000m },
            new { Id = Guid.Parse("20000000-0000-0000-0000-000000000003"), BillerId = Guid.Parse("10000000-0000-0000-0000-000000000003"), Name = "Mobile Top-Up", RequiredFields = "[\"phoneNumber\"]", MinAmount = 5m, MaxAmount = 10000m },
            new { Id = Guid.Parse("20000000-0000-0000-0000-000000000004"), BillerId = Guid.Parse("10000000-0000-0000-0000-000000000004"), Name = "Internet", RequiredFields = "[\"accountNumber\"]", MinAmount = 5m, MaxAmount = 10000m });
    }
}
