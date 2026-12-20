namespace PayLink.Api.Modules.Billers;

public sealed record BillerServiceAdminEntry(
    Guid BillerServiceId,
    Guid BillerId,
    string Name,
    string RequiredFields,
    decimal MinAmount,
    decimal MaxAmount);

public sealed record BillerAdminEntry(
    Guid BillerId,
    string Code,
    string Name,
    string Protocol,
    bool IsActive,
    IReadOnlyList<BillerServiceAdminEntry> Services);

public sealed record CreateBillerRequest(string Code, string Name, string Protocol);

public sealed record AddBillerServiceRequest(
    string Name,
    string? RequiredFields,
    decimal MinAmount,
    decimal MaxAmount);

/// <summary>
/// US-06 / UC-12: an administrator adds billers and services and disables a biller, so customers can
/// no longer start new payments through it. The Billers module owns these tables (ADR-003).
/// </summary>
public interface IBillerAdministration
{
    Task<IReadOnlyList<BillerAdminEntry>> ListAllAsync(CancellationToken ct = default);

    Task<BillerAdminEntry> CreateBillerAsync(CreateBillerRequest request, CancellationToken ct = default);

    Task<BillerAdminEntry> SetBillerActiveAsync(Guid billerId, bool isActive, CancellationToken ct = default);

    Task<BillerServiceAdminEntry> AddServiceAsync(
        Guid billerId,
        AddBillerServiceRequest request,
        CancellationToken ct = default);

    Task<BillerServiceAdminEntry> UpdateServiceAsync(
        Guid billerServiceId,
        AddBillerServiceRequest request,
        CancellationToken ct = default);
}

/// <summary>Thrown when a biller code is already taken; the API turns it into 409.</summary>
public class DuplicateBillerCodeException : Exception
{
    public DuplicateBillerCodeException(string code)
        : base($"A biller with code '{code}' already exists.")
    {
        Code = code;
    }

    public string Code { get; }
}
