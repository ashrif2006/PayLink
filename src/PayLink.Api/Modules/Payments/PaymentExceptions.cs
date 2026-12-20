namespace PayLink.Api.Modules.Payments;

public sealed class PaymentValidationException : Exception
{
    public PaymentValidationException(string message) : base(message) { }
}

public sealed class PaymentServiceNotFoundException : Exception
{
    public PaymentServiceNotFoundException(Guid serviceId)
        : base($"Biller service '{serviceId}' was not found or is inactive.") { }
}

public sealed class PaymentNotFoundException : Exception
{
    public PaymentNotFoundException(Guid paymentId)
        : base($"Payment '{paymentId}' was not found.") { }
}

public sealed class PaymentNotRefundableException : Exception
{
    public PaymentNotRefundableException(Guid paymentId, PaymentStatus status)
        : base($"Payment '{paymentId}' is {status} and can only be refunded when it is Completed.")
    {
        PaymentId = paymentId;
        Status = status;
    }

    public Guid PaymentId { get; }
    public PaymentStatus Status { get; }
}

public sealed class PaymentIdempotencyConflictException : Exception
{
    public PaymentIdempotencyConflictException()
        : base("The idempotency key has already been used with a different request.") { }
}

public sealed class BillerGatewayUnavailableException : Exception
{
    public BillerGatewayUnavailableException(string billerCode, Exception innerException)
        : base($"No payment gateway is configured for biller '{billerCode}'.", innerException) { }
}
