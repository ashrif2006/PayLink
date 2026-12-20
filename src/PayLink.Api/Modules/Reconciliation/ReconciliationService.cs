using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;
using PayLink.Api.Modules.Payments;
using PayLink.Api.Modules.Wallet;

namespace PayLink.Api.Modules.Reconciliation;

public sealed class ReconciliationService(AppDbContext db) : IReconciliationService
{
    public Task<ReconciliationReportResponse> GenerateAsync(
        DateOnly? reconciliationDate = null,
        CancellationToken ct = default)
        => GenerateDailyReportAsync(reconciliationDate, ct)
            .ContinueWith(task => ToResponse(task.Result), ct);

    public async Task<IReadOnlyList<ReconciliationReportResponse>> ListAsync(
        int limit = 30,
        CancellationToken ct = default)
    {
        var reports = await db.ReconciliationReports
            .AsNoTracking()
            .OrderByDescending(r => r.SettlementDate)
            .ThenByDescending(r => r.CreatedAt)
            .Take(Math.Clamp(limit, 1, 200))
            .ToListAsync(ct);

        return reports.Select(ToResponse).ToList();
    }

    public async Task<ReconciliationReportResponse?> GetAsync(Guid reportId, CancellationToken ct = default)
    {
        var report = await db.ReconciliationReports
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == reportId, ct);

        return report is null ? null : ToResponse(report);
    }

    public async Task<ReconciliationReportResponse> ReconcileWithSettlementFileAsync(
        Guid billerId,
        DateOnly settlementDate,
        string settlementFileContent,
        CancellationToken ct = default)
    {
        if (billerId == Guid.Empty)
            throw new ArgumentException("A biller is required.", nameof(billerId));

        var records = SettlementFile.Parse(settlementFileContent);
        var start = settlementDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = start.AddDays(1);

        var serviceIds = await db.BillerServices
            .AsNoTracking()
            .Where(service => service.BillerId == billerId)
            .Select(service => service.Id)
            .ToListAsync(ct);

        var payments = await db.Payments
            .AsNoTracking()
            .Where(payment => serviceIds.Contains(payment.BillerServiceId) &&
                              payment.CreatedAt >= start &&
                              payment.CreatedAt < end)
            .ToListAsync(ct);

        var byReference = new Dictionary<string, Payment>(StringComparer.OrdinalIgnoreCase);
        foreach (var payment in payments)
        {
            if (!string.IsNullOrWhiteSpace(payment.BillerReference))
                byReference[payment.BillerReference!] = payment;
            byReference[payment.Id.ToString()] = payment;
        }

        var discrepancies = new List<ReconciliationDiscrepancy>();
        var matched = new HashSet<Guid>();

        foreach (var record in records)
        {
            if (!byReference.TryGetValue(record.Reference, out var payment))
            {
                discrepancies.Add(new ReconciliationDiscrepancy(
                    "SettlementWithoutPayment",
                    $"The biller settlement file reports '{record.Reference}' as {record.Status}, " +
                    "but PayLink has no matching payment.",
                    ActualAmount: record.Amount));
                continue;
            }

            matched.Add(payment.Id);

            if (record.Amount != payment.TotalAmount)
            {
                discrepancies.Add(new ReconciliationDiscrepancy(
                    "SettlementAmountMismatch",
                    $"The biller settlement amount differs from the payment total for '{record.Reference}'.",
                    payment.Id,
                    ExpectedAmount: payment.TotalAmount,
                    ActualAmount: record.Amount));
            }

            var billerSaysPaid = record.Status == "paid";
            var billerSaysFailed = record.Status == "failed";

            if (billerSaysPaid && payment.Status == PaymentStatus.Failed)
            {
                discrepancies.Add(new ReconciliationDiscrepancy(
                    "BillerPaidButPayLinkFailed",
                    $"The biller reports '{record.Reference}' as paid, but PayLink recorded the payment as Failed.",
                    payment.Id,
                    ExpectedAmount: payment.TotalAmount,
                    ActualAmount: record.Amount));
            }
            else if (billerSaysPaid && payment.Status == PaymentStatus.Unknown)
            {
                discrepancies.Add(new ReconciliationDiscrepancy(
                    "BillerPaidButPayLinkUnknown",
                    $"The biller reports '{record.Reference}' as paid, but the payment is still Unknown in PayLink.",
                    payment.Id,
                    ExpectedAmount: payment.TotalAmount,
                    ActualAmount: record.Amount));
            }
            else if (billerSaysFailed && payment.Status == PaymentStatus.Completed)
            {
                discrepancies.Add(new ReconciliationDiscrepancy(
                    "BillerFailedButPayLinkCompleted",
                    $"The biller reports '{record.Reference}' as failed, but PayLink recorded the payment as Completed.",
                    payment.Id,
                    ExpectedAmount: payment.TotalAmount,
                    ActualAmount: record.Amount));
            }
        }

        foreach (var payment in payments)
        {
            if (matched.Contains(payment.Id))
                continue;

            discrepancies.Add(new ReconciliationDiscrepancy(
                "PaymentMissingFromSettlementFile",
                "The payment exists in PayLink but not in the biller settlement file.",
                payment.Id,
                ExpectedAmount: payment.TotalAmount,
                ActualAmount: 0m));
        }

        var serialized = JsonSerializer.Serialize(discrepancies);
        var report = await db.ReconciliationReports
            .SingleOrDefaultAsync(
                existing => existing.BillerId == billerId && existing.SettlementDate == settlementDate,
                ct);

        if (report is null)
        {
            report = new ReconciliationReport(billerId, settlementDate, serialized);
            db.ReconciliationReports.Add(report);
        }
        else
        {
            report.ReplaceDiscrepancies(serialized);
        }

        await db.SaveChangesAsync(ct);
        return ToResponse(report);
    }

    private static ReconciliationReportResponse ToResponse(ReconciliationReport report)
    {
        IReadOnlyList<ReconciliationDiscrepancy> discrepancies;

        try
        {
            discrepancies = JsonSerializer.Deserialize<List<ReconciliationDiscrepancy>>(report.Discrepancies)
                ?? new List<ReconciliationDiscrepancy>();
        }
        catch (JsonException)
        {
            discrepancies = Array.Empty<ReconciliationDiscrepancy>();
        }

        return new ReconciliationReportResponse(
            report.Id,
            report.BillerId,
            report.SettlementDate,
            discrepancies,
            report.CreatedAt);
    }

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

            if (payment.Status is not (PaymentStatus.Completed or PaymentStatus.Failed or PaymentStatus.Refunded))
                continue;

            var entries = paymentLedgerEntries
                .Where(entry => entry.PaymentId == payment.Id)
                .ToArray();
            // A refunded payment was captured first, so the capture is still the settlement entry.
            var expectedSettlement = payment.Status == PaymentStatus.Failed
                ? LedgerEntryType.Release
                : LedgerEntryType.Capture;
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

            var refunds = entries
                .Where(entry => entry.EntryType == LedgerEntryType.Refund)
                .Sum(entry => entry.Amount);
            if (payment.Status == PaymentStatus.Refunded)
            {
                if (refunds == 0)
                {
                    discrepancies.Add(new ReconciliationDiscrepancy(
                        "MissingRefund",
                        "No wallet refund entry exists for this refunded payment.",
                        payment.Id,
                        ExpectedAmount: payment.TotalAmount,
                        ActualAmount: 0m));
                }
                else if (refunds != payment.TotalAmount)
                {
                    discrepancies.Add(new ReconciliationDiscrepancy(
                        "IncorrectRefundAmount",
                        "The wallet refund amount does not match the payment total.",
                        payment.Id,
                        ExpectedAmount: payment.TotalAmount,
                        ActualAmount: refunds));
                }
            }
            else if (refunds > 0)
            {
                discrepancies.Add(new ReconciliationDiscrepancy(
                    "UnexpectedRefund",
                    "A wallet refund exists for a payment that is not refunded.",
                    payment.Id));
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
