using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Wallet;

namespace PayLink.Api.Modules.Reconciliation;

public sealed class ReconciliationService(AppDbContext db)
{
    public async Task<ReconciliationReport> GenerateDailyReportAsync(
        DateOnly? reconciliationDate = null,
        CancellationToken cancellationToken = default)
    {
        var date = reconciliationDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var start = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = start.AddDays(1);

        var eventPaymentIds = await db.PaymentEvents
            .AsNoTracking()
            .Where(e => e.CreatedAt >= start && e.CreatedAt < end &&
                        (e.ToStatus == PaymentStatus.Completed ||
                         e.ToStatus == PaymentStatus.Failed ||
                         e.ToStatus == PaymentStatus.Unknown))
            .Select(e => e.PaymentId)
            .ToListAsync(cancellationToken);
        var dailyLedgerEntries = await db.LedgerEntries
            .AsNoTracking()
            .Where(e => e.CreatedAt >= start && e.CreatedAt < end)
            .ToListAsync(cancellationToken);
        var paymentIds = eventPaymentIds
            .Concat(dailyLedgerEntries
                .Where(entry => entry.PaymentId.HasValue)
                .Select(entry => entry.PaymentId!.Value))
            .ToHashSet();

        var payments = await db.Payments
            .AsNoTracking()
            .Where(payment => paymentIds.Contains(payment.Id) ||
                              (payment.CreatedAt >= start && payment.CreatedAt < end))
            .ToListAsync(cancellationToken);
        var paymentById = payments.ToDictionary(payment => payment.Id);
        var relevantPaymentIds = paymentById.Keys.ToArray();
        var paymentLedgerEntries = relevantPaymentIds.Length == 0
            ? new List<LedgerEntry>()
            : await db.LedgerEntries
                .AsNoTracking()
                .Where(entry => entry.PaymentId.HasValue &&
                                relevantPaymentIds.Contains(entry.PaymentId.Value))
                .ToListAsync(cancellationToken);

        var discrepancies = new List<ReconciliationDiscrepancy>();
        foreach (var payment in payments)
        {
            if (payment.Status == PaymentStatus.Unknown)
            {
                discrepancies.Add(new ReconciliationDiscrepancy(
                    "UnresolvedUnknownPayment",
                    "The biller outcome remains unconfirmed; manual or authoritative biller review is required.",
                    payment.Id,
                    ExpectedAmount: payment.TotalAmount));
                continue;
            }

            if (payment.Status is not (PaymentStatus.Completed or PaymentStatus.Failed))
                continue;

            var entries = paymentLedgerEntries
                .Where(entry => entry.PaymentId == payment.Id)
                .ToArray();
            var expectedSettlement = payment.Status == PaymentStatus.Completed
                ? LedgerEntryType.Capture
                : LedgerEntryType.Release;
            var holds = entries
                .Where(entry => entry.EntryType == LedgerEntryType.Hold)
                .Sum(entry => entry.Amount);
            var settlement = entries
                .Where(entry => entry.EntryType == expectedSettlement)
                .Sum(entry => entry.Amount);

            if (holds == 0)
            {
                discrepancies.Add(new ReconciliationDiscrepancy(
                    "MissingHold",
                    "No wallet hold entry exists for this payment.",
                    payment.Id,
                    ExpectedAmount: payment.TotalAmount,
                    ActualAmount: 0m));
            }
            else if (holds != payment.TotalAmount)
            {
                discrepancies.Add(new ReconciliationDiscrepancy(
                    "IncorrectHoldAmount",
                    "The wallet hold amount does not match the payment total.",
                    payment.Id,
                    ExpectedAmount: payment.TotalAmount,
                    ActualAmount: holds));
            }

            if (settlement == 0)
            {
                discrepancies.Add(new ReconciliationDiscrepancy(
                    payment.Status == PaymentStatus.Completed
                        ? "MissingCapture"
                        : "MissingRelease",
                    payment.Status == PaymentStatus.Completed
                        ? "No wallet capture entry exists for this completed payment."
                        : "No wallet release entry exists for this failed payment.",
                    payment.Id,
                    ExpectedAmount: payment.TotalAmount,
                    ActualAmount: 0m));
            }
            else if (settlement != payment.TotalAmount)
            {
                discrepancies.Add(new ReconciliationDiscrepancy(
                    "AmountMismatch",
                    "The wallet settlement amount does not match the payment total.",
                    payment.Id,
                    ExpectedAmount: payment.TotalAmount,
                    ActualAmount: settlement));
            }

            if (entries.Any(entry => !string.Equals(entry.Currency, payment.Currency, StringComparison.OrdinalIgnoreCase)))
            {
                discrepancies.Add(new ReconciliationDiscrepancy(
                    "CurrencyMismatch",
                    "A wallet ledger entry currency does not match the payment currency.",
                    payment.Id));
            }

            if (payment.Status == PaymentStatus.Completed &&
                entries.Any(entry => entry.EntryType == LedgerEntryType.Release))
            {
                discrepancies.Add(new ReconciliationDiscrepancy(
                    "UnexpectedRelease",
                    "A completed payment also has a wallet release operation.",
                    payment.Id));
            }
            else if (payment.Status == PaymentStatus.Failed &&
                     entries.Any(entry => entry.EntryType == LedgerEntryType.Capture))
            {
                discrepancies.Add(new ReconciliationDiscrepancy(
                    "UnexpectedCapture",
                    "A failed payment also has a wallet capture operation.",
                    payment.Id));
            }
        }

        foreach (var entry in dailyLedgerEntries.Where(entry => entry.PaymentId.HasValue))
        {
            if (!paymentById.ContainsKey(entry.PaymentId!.Value))
            {
                var matchingPaymentExists = await db.Payments
                    .AsNoTracking()
                    .AnyAsync(payment => payment.Id == entry.PaymentId.Value, cancellationToken);
                if (!matchingPaymentExists)
                {
                    discrepancies.Add(new ReconciliationDiscrepancy(
                        "LedgerEntryWithoutPayment",
                        "This wallet ledger operation references a payment record that does not exist.",
                        entry.PaymentId,
                        entry.Id,
                        ActualAmount: entry.Amount));
                }
            }
        }

        var serializedDiscrepancies = JsonSerializer.Serialize(discrepancies);
        var report = await db.ReconciliationReports
            .SingleOrDefaultAsync(
                existing => existing.BillerId == null && existing.SettlementDate == date,
                cancellationToken);
        if (report is null)
        {
            report = new ReconciliationReport(date, serializedDiscrepancies);
            db.ReconciliationReports.Add(report);
        }
        else
        {
            report.ReplaceDiscrepancies(serializedDiscrepancies);
        }

        await db.SaveChangesAsync(cancellationToken);
        return report;
    }
}
