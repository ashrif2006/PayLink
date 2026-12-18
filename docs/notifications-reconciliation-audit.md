# Notifications, reconciliation, and audit

## Notifications

Payment transitions are persisted as `PaymentEvent` records in the same database transaction as
the payment state change. A background observer polls committed `Completed` and `Failed` events,
then creates one pending SMS record and one pending push record per event. The unique event/channel
index makes repeat event processing idempotent. A separate background worker delivers pending
records, persists attempt state, and marks a record `UNDELIVERED` after three failed attempts.
Notification work never runs in the payment request.

The SMS and push senders are simulated because this repository has no provider credentials,
customer phone numbers, or device tokens. They log a simulated delivery and can be replaced through
`INotificationSender`. A provider implementation should use the notification ID as its idempotency
key to avoid repeating an external delivery if the process stops after the provider accepts a
message but before the success status is saved. `NotificationId` is reused for every retry. Exactly
once external delivery cannot be guaranteed without provider-side idempotency support.

Failed deliveries are persisted as `Failed` rows with `NextAttemptAt` set to 30 seconds after the
first failure and 2 minutes after the second failure. The third failed attempt becomes `Undelivered`.
`Sending` rows use a five-minute lease; stale rows are recovered without starting another retry
before backoff has elapsed. SQL Server row versions and sender status transitions coordinate
concurrent workers, but crash timing can still leave provider acceptance and persistence outcomes
uncertain. Every payment event/channel pair remains protected by the unique database constraint.

## Audit

The audit observer records payment lifecycle transitions and wallet ledger entries with entity,
timestamp, and a small JSON context. Payment events have no actor field, so their audit `ActorId`
remains null; `InitiatedByUserId` is preserved only as contextual payment data, not attributed as
the actor for every transition. Wallet ledger entries also do not preserve an initiating actor, so
their audit `ActorId` remains null. `IAuditLogWriter` is the entry point for other modules to record
administrative operations when the actual actor is known. Existing block/unblock operations do not
carry an authenticated actor ID through `IUserDirectory`, so actor-specific administrative audit
records require that identity to be made available by the calling layer.

The application context rejects audit updates and deletes, and the SQL Server migration adds a
trigger enforcing the same rule.

## Reconciliation

The daily worker compares committed payment state with wallet ledger operations and stores one
refreshable report per UTC date. It reports missing or mismatched holds/captures/releases,
orphaned payment-linked ledger entries, and all payments still in `Unknown`. Reports do not change
payment status or wallet balances. This repository does not yet provide biller settlement files or
an authoritative biller confirmation interface, so reconciliation currently covers internal
payment and wallet records only; `Unknown` outcomes remain unresolved.

Apply the new schema with:

```powershell
dotnet ef database update --project src\PayLink.Api\PayLink.Api.csproj
```
