using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Wallet;

namespace PayLink.Api.Modules.Audit;

public sealed class AuditEventPollingService(
    AppDbContext db,
    AuditLogWriter writer,
    ILogger<AuditEventPollingService> logger)
{
    public async Task ProcessBatchAsync(CancellationToken cancellationToken = default)
    {
        var paymentEvents = await (
            from paymentEvent in db.PaymentEvents.AsNoTracking()
            join payment in db.Payments.AsNoTracking()
                on paymentEvent.PaymentId equals payment.Id
            where !db.AuditLogs.Any(log =>
                log.SourceType == "PaymentEvent" &&
                log.SourceRecordId == paymentEvent.Id)
            orderby paymentEvent.CreatedAt
            select new
            {
                paymentEvent.Id,
                paymentEvent.PaymentId,
                paymentEvent.FromStatus,
                paymentEvent.ToStatus,
                payment.InitiatedByUserId,
                payment.Amount,
                payment.Currency
            })
            .Take(100)
            .ToListAsync(cancellationToken);

        foreach (var paymentEvent in paymentEvents)
        {
            try
            {
                await writer.AddAsync(
                    null,
                    $"Payment status changed to {paymentEvent.ToStatus}",
                    null,
                    nameof(Payment),
                    paymentEvent.PaymentId,
                    JsonSerializer.Serialize(new
                    {
                        paymentEvent.FromStatus,
                        paymentEvent.ToStatus,
                        paymentEvent.InitiatedByUserId,
                        paymentEvent.Amount,
                        paymentEvent.Currency
                    }),
                    "PaymentEvent",
                    paymentEvent.Id,
                    cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Could not audit payment event {PaymentEventId}.", paymentEvent.Id);
            }
        }

        var ledgerMovements = await (
            from entry in db.LedgerEntries.AsNoTracking()
            where !db.AuditLogs.Any(log =>
                log.SourceType == "LedgerEntry" &&
                log.SourceRecordId == entry.Id)
            orderby entry.CreatedAt
            select new
            {
                entry.Id,
                entry.WalletId,
                entry.PaymentId,
                entry.EntryType,
                entry.Amount,
                entry.Currency
            })
            .Take(100)
            .ToListAsync(cancellationToken);

        foreach (var movement in ledgerMovements)
        {
            try
            {
                await writer.AddAsync(
                    null,
                    $"Wallet movement: {movement.EntryType}",
                    null,
                    nameof(LedgerEntry),
                    movement.Id,
                    JsonSerializer.Serialize(new
                    {
                        movement.WalletId,
                        movement.PaymentId,
                        movement.EntryType,
                        movement.Amount,
                        movement.Currency
                    }),
                    "LedgerEntry",
                    movement.Id,
                    cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Could not audit ledger movement {LedgerEntryId}.", movement.Id);
            }
        }
    }
}
