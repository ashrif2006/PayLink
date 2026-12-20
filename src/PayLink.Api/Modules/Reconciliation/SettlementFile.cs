namespace PayLink.Api.Modules.Reconciliation;

/// <summary>One line of a biller settlement file: what the biller says it did with a payment.</summary>
public sealed record SettlementRecord(string Reference, string Status, decimal Amount);

public sealed record SettlementFileRequest(Guid BillerId, DateOnly Date, string Content);

/// <summary>
/// US-25: reads a biller settlement file. The format is a CSV with one payment per line:
/// <c>reference,status,amount</c>, where status is Paid, Failed or Unknown. A header line is
/// accepted and ignored.
/// </summary>
public static class SettlementFile
{
    public static IReadOnlyList<SettlementRecord> Parse(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
            throw new ArgumentException("The settlement file is empty.", nameof(content));

        var records = new List<SettlementRecord>();

        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
                continue;

            var parts = line.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length != 3)
                throw new ArgumentException($"Settlement line '{line}' must have reference,status,amount.");

            if (records.Count == 0 &&
                string.Equals(parts[0], "reference", StringComparison.OrdinalIgnoreCase))
            {
                continue; // header
            }

            if (!decimal.TryParse(parts[2], System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.InvariantCulture, out var amount))
            {
                throw new ArgumentException($"Settlement line '{line}' has an invalid amount.");
            }

            var status = parts[1].ToLowerInvariant();
            if (status is not ("paid" or "failed" or "unknown"))
                throw new ArgumentException($"Settlement line '{line}' has an unknown status.");

            records.Add(new SettlementRecord(parts[0], status, amount));
        }

        return records;
    }
}
