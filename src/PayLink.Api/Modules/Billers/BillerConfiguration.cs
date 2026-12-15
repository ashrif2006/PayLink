using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PayLink.Api.Modules.Billers;

public class BillerConfiguration : IEntityTypeConfiguration<Biller>
{
    public void Configure(EntityTypeBuilder<Biller> b)
    {
        b.ToTable("Billers");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(50).IsRequired();
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Protocol).HasMaxLength(50).IsRequired();
        b.Property(x => x.IsActive).IsRequired();

        b.HasIndex(x => x.Code).IsUnique();

        b.HasMany(x => x.Services)
         .WithOne()
         .HasForeignKey(s => s.BillerId)
         .OnDelete(DeleteBehavior.Cascade);

        b.Navigation(x => x.Services)
         .UsePropertyAccessMode(PropertyAccessMode.Field);

        // Codes match IBillerGateway.BillerId in Modules/Billers/Gateways.
        b.HasData(
            new { Id = Guid.Parse("10000000-0000-0000-0000-000000000001"), Code = BillerCodes.ElectroCo, Name = "ElectroCo", Protocol = "JSON", IsActive = true },
            new { Id = Guid.Parse("10000000-0000-0000-0000-000000000002"), Code = BillerCodes.AquaCo, Name = "AquaCo", Protocol = "XML", IsActive = true },
            new { Id = Guid.Parse("10000000-0000-0000-0000-000000000003"), Code = BillerCodes.TopUpNet, Name = "TopUpNet", Protocol = "Custom", IsActive = true },
            new { Id = Guid.Parse("10000000-0000-0000-0000-000000000004"), Code = BillerCodes.NetCo, Name = "NetCo", Protocol = "CSV", IsActive = true });
    }
}
