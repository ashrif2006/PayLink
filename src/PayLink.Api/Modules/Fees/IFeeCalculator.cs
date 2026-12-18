using System;
using System.Threading;
using System.Threading.Tasks;

namespace PayLink.Api.Modules.Fees;

public interface IFeeCalculator
{
    Task<decimal> CalculateAsync(
        Guid billerServiceId,
        decimal amount,
        CancellationToken cancellationToken = default);
}