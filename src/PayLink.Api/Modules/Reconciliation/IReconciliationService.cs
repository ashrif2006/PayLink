namespace PayLink.Api.Modules.Reconciliation;

public sealed record ReconciliationReportResponse(
    Guid Id,
    Guid? BillerId,
    DateOnly SettlementDate,
    IReadOnlyList<ReconciliationDiscrepancy> Discrepancies,
    DateTime CreatedAt);

/// <summary>US-25 / UC-16: the operations user generates and reviews reconciliation reports.</summary>
public interface IReconciliationService
{
    Task<ReconciliationReportResponse> GenerateAsync(
        DateOnly? reconciliationDate = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<ReconciliationReportResponse>> ListAsync(
        int limit = 30,
        CancellationToken ct = default);

    Task<ReconciliationReportResponse?> GetAsync(Guid reportId, CancellationToken ct = default);

    /// <summary>
    /// US-25: compares one biller's settlement file for a day with the internal payment records and
    /// stores the mismatches as that biller's report for the day.
    /// </summary>
    Task<ReconciliationReportResponse> ReconcileWithSettlementFileAsync(
        Guid billerId,
        DateOnly settlementDate,
        string settlementFileContent,
        CancellationToken ct = default);
}
