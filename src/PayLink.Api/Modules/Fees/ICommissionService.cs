using PayLink.Api.Modules.Payments;

namespace PayLink.Api.Modules.Fees;

public interface ICommissionService
{
    Task CreditAsync(
        Payment payment,
        CancellationToken ct = default);
}