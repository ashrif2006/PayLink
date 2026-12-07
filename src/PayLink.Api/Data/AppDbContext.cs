using Microsoft.EntityFrameworkCore;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;

namespace PayLink.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(b =>
        {
            b.ToTable("Users");
            b.HasKey(x => x.Id);
            b.Property(x => x.Name).HasMaxLength(200).IsRequired();
            b.Property(x => x.Role).HasConversion<int>().IsRequired();
            b.Property(x => x.VerificationLevel).HasConversion<int>().IsRequired();
            b.Property(x => x.IsBlocked).IsRequired();
            b.Property(x => x.BlockedUntil);

            b.HasData(new
            {
                Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
                Name = "Ahmed Ashraf",
                Role = UserRole.Customer,
                VerificationLevel = VerificationLevel.Basic,
                IsBlocked = false
            });
        });

        modelBuilder.Entity<Wallet>(b =>
        {
            b.ToTable("Wallets");
            b.HasKey(x => x.Id);
            b.Property(x => x.UserId).IsRequired();
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.CreatedAt).IsRequired();

            b.HasIndex(x => x.UserId).IsUnique();

            b.HasOne<User>()
             .WithMany()
             .HasForeignKey(x => x.UserId)
             .OnDelete(DeleteBehavior.Restrict);

            b.HasMany(x => x.Entries)
             .WithOne()
             .HasForeignKey(e => e.WalletId)
             .OnDelete(DeleteBehavior.Cascade);

            b.Navigation(x => x.Entries)
             .UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<LedgerEntry>(b =>
        {
            b.ToTable("LedgerEntries");
            b.HasKey(x => x.Id);
            b.Property(x => x.EntryType).HasConversion<int>().IsRequired();
            b.Property(x => x.Amount).HasPrecision(12, 2).IsRequired();
            b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            b.Property(x => x.Reference).HasMaxLength(200);
            b.Property(x => x.CreatedAt).IsRequired();

            b.HasIndex(x => new { x.WalletId, x.CreatedAt });
        });
    }
}