using Microsoft.EntityFrameworkCore;
using PayLink.Api.Data;

namespace PayLink.Api.Modules.Payments;

public sealed class DisputeService(AppDbContext db, IPaymentService payments) : IDisputeService
{
    public async Task<DisputeResponse> OpenAsync(
        Guid paymentId,
        Guid openedByUserId,
        string reason,
        CancellationToken ct = default)
    {
        var paymentExists = await db.Payments.AnyAsync(p => p.Id == paymentId, ct);
        if (!paymentExists)
            throw new PaymentNotFoundException(paymentId);

        var dispute = new PaymentDispute(paymentId, openedByUserId, reason);
        db.PaymentDisputes.Add(dispute);
        await db.SaveChangesAsync(ct);

        return ToResponse(dispute);
    }

    public async Task<IReadOnlyList<DisputeResponse>> ListAsync(
        DisputeStatus? status = null,
        CancellationToken ct = default)
    {
        var disputes = db.PaymentDisputes.AsNoTracking();

        if (status is DisputeStatus filter)
            disputes = disputes.Where(d => d.Status == filter);

        var rows = await disputes
            .OrderByDescending(d => d.OpenedAt)
            .Take(200)
            .ToListAsync(ct);

        return rows.Select(ToResponse).ToList();
    }

    public async Task<DisputeResponse> ResolveAsync(
        Guid disputeId,
        bool upheld,
        string resolution,
        bool refund,
        CancellationToken ct = default)
    {
        var dispute = await db.PaymentDisputes
            .SingleOrDefaultAsync(d => d.Id == disputeId, ct)
            ?? throw new KeyNotFoundException($"Dispute '{disputeId}' was not found.");

        if (dispute.Status != DisputeStatus.Open)
            throw new DisputeAlreadyResolvedException(dispute.Id, dispute.Status);

        if (upheld && refund)
        {
            var payment = await db.Payments
                .AsNoTracking()
                .SingleAsync(p => p.Id == dispute.PaymentId, ct);

            // The refund belongs to the customer's wallet, so it is requested for the payer.
            await payments.RefundAsync(payment.InitiatedByUserId, payment.Id, ct);
        }

        dispute.Resolve(upheld, resolution);
        await db.SaveChangesAsync(ct);

        return ToResponse(dispute);
    }

    private static DisputeResponse ToResponse(PaymentDispute dispute)
        => new(
            dispute.Id,
            dispute.PaymentId,
            dispute.OpenedByUserId,
            dispute.Reason,
            dispute.Status,
            dispute.Resolution,
            dispute.OpenedAt,
            dispute.ResolvedAt);
}
