using Microsoft.EntityFrameworkCore;
using PayLink.Api.Modules.Audit;
using PayLink.Api.Modules.Billers;
using PayLink.Api.Modules.Fees;
using PayLink.Api.Modules.Notifications;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Reconciliation;
using PayLink.Api.Modules.Users;
using PayLink.Api.Modules.Wallet;

namespace PayLink.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnsureAuditLogsAreImmutable();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        EnsureAuditLogsAreImmutable();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    // Accounts and Wallet
    public DbSet<User> Users => Set<User>();
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();

    // Biller Catalog
    public DbSet<Biller> Billers => Set<Biller>();
    public DbSet<BillerService> BillerServices => Set<BillerService>();

    // Payment Processing
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentEvent> PaymentEvents => Set<PaymentEvent>();
    public DbSet<PaymentDispute> PaymentDisputes => Set<PaymentDispute>();

    // Fees and Commissions
    public DbSet<FeeRule> FeeRules => Set<FeeRule>();
    public DbSet<Promotion> Promotions => Set<Promotion>();
    public DbSet<CommissionEntry> CommissionEntries => Set<CommissionEntry>();

    // Notifications
    public DbSet<Notification> Notifications => Set<Notification>();

    // Reconciliation
    public DbSet<ReconciliationReport> ReconciliationReports => Set<ReconciliationReport>();

    // Shared auditing
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Each module owns its own mapping: Modules/<Module>/<Entity>Configuration.cs (ADR-003).
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    private void EnsureAuditLogsAreImmutable()
    {
        if (ChangeTracker.Entries<AuditLog>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException("Audit records cannot be modified or deleted.");
        }
    }
}