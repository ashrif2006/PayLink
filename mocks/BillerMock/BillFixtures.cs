namespace BillerMock;

/// <summary>How a biller treats one account number.</summary>
public enum BillStatus
{
    Outstanding,
    AlreadyPaid,
    Refused
}

/// <summary>The bill a biller holds for one account.</summary>
public sealed record Bill(string Account, string CustomerName, decimal Amount, BillStatus Status, string? Reason);

/// <summary>The biller's answer to a payment attempt.</summary>
public sealed record PaymentOutcome(bool Success, string? BillerReference, string? Reason);

/// <summary>
/// The four billers' data, kept in one place so the demo repeats exactly:
/// an account starting with "000" is already paid, one starting with "9" is refused,
/// anything else is an outstanding bill.
/// </summary>
public static class BillFixtures
{
    public const decimal ElectroCoAmount = 100m;
    public const decimal AquaCoAmount = 150m;
    public const decimal TopUpNetAmount = 75m;
    public const decimal NetCoAmount = 200m;

    public static Bill For(decimal amount, string customerName, string account)
    {
        var normalized = (account ?? string.Empty).Trim();
        if (normalized.Length == 0)
            throw new ArgumentException("Account is required.", nameof(account));

        if (normalized.StartsWith("000", StringComparison.Ordinal))
            return new Bill(normalized, customerName, amount, BillStatus.AlreadyPaid, "The bill was already paid.");

        if (normalized.StartsWith("9", StringComparison.Ordinal))
            return new Bill(normalized, customerName, amount, BillStatus.Refused, "The account is blocked at the biller.");

        return new Bill(normalized, customerName, amount, BillStatus.Outstanding, null);
    }

    /// <summary>The payment answer for an account, using the same three rules as <see cref="For"/>.</summary>
    public static PaymentOutcome Pay(string account, string referencePrefix, string reference)
    {
        var bill = For(0m, string.Empty, account);
        return bill.Status switch
        {
            BillStatus.Refused => new PaymentOutcome(false, null, bill.Reason),
            BillStatus.AlreadyPaid => new PaymentOutcome(false, null, bill.Reason),
            _ => new PaymentOutcome(true, $"{referencePrefix}-{reference}", null)
        };
    }

    /// <summary>The status word used by the JSON, XML and CSV billers.</summary>
    public static string Wire(BillStatus status) => status switch
    {
        BillStatus.AlreadyPaid => "paid",
        BillStatus.Refused => "refused",
        _ => "outstanding"
    };
}
