using PayLink.Api.Modules.Users;

namespace PayLink.Api.Modules.Fraud;

/// <summary>
/// What one fraud check needs to decide, passed along the chain (Chain of Responsibility). Rules read
/// it and never change it, so the order of the chain cannot change the answer.
/// </summary>
public sealed record FraudContext(User User, decimal Amount);
