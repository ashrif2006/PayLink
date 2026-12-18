namespace PayLink.Api.Modules.Reconciliation;

public sealed record ReconciliationDiscrepancy(
    string Code,
    string Description,
    Guid? PaymentId = null,
    Guid? LedgerEntryId = null,
    decimal? ExpectedAmount = null,
    decimal? ActualAmount = null);
