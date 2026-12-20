# ElectroCo API v2: change request

Brief section 2.4 asks for one change that only the ElectroCo integration absorbs: field names change,
amounts move from pounds to piasters, and every request must be signed. Nothing outside
`Modules/Billers` may need to change, and the report has to list the files that changed.

## What changed on the wire

| | v1 (unchanged) | v2 (new) |
|---|---|---|
| Inquiry | `GET /electroco/inquiry?account=` | `GET /electroco/v2/bill-inquiry?meter=` |
| Inquiry fields | `account`, `customerName`, `amount`, `alreadyPaid`, `status`, `reason` | `meterNumber`, `customer`, `amountDuePiasters`, `state` (`unpaid` / `settled` / `blocked`), `note` |
| Payment | `POST /electroco/pay` with `account`, `amount`, `reference` | `POST /electroco/v2/settle` with `meterNumber`, `amountPiasters`, `paymentRef` |
| Payment fields | `success`, `billerReference`, `reason` | `accepted`, `providerRef`, `declineReason` |
| Amounts | decimal pounds (`100.00`) | integer piasters (`10000`) |
| Signing | none | `X-ElectroCo-Timestamp` + `X-ElectroCo-Signature` on every request |

The signature is HMAC-SHA256, hex lowercase, over:

```
{timestamp}\n{METHOD}\n{pathAndQuery}\n{body}
```

`body` is empty for GET. The timestamp is Unix seconds and travels in its own header, so the biller can
reject a stale request. The key comes from configuration (`Billers:ElectroCoSigningKey`).

Amounts are converted in exactly two places, both in `ElectroCoGatewayV2`: `ToPiasters` on the way out
and `FromPiasters` on the way in. Everything inside PayLink stays a `decimal` in pounds.

## How to switch

`src/PayLink.Api/appsettings.json`:

```json
"Billers": {
  "BaseUrl": "http://localhost:5099",
  "ElectroCoVersion": "v1",
  "ElectroCoSigningKey": "dev-electroco-signing-key-change-me"
}
```

- `ElectroCoVersion` = `v1` (default) or `v2`. Anything else, or a missing value, means v1.
- `ElectroCoSigningKey` is only read when v2 is selected. The committed value is a development
  placeholder; a real deployment sets it in user-secrets or the environment, like the connection string.
- `Program.cs` asks `ElectroCoGatewaySelector.Create(...)` for the adapter, so the choice is one setting.
  The mock reads the same key from `ElectroCoSigningKey` or falls back to the same placeholder.

## Files added

| File | Why |
|---|---|
| `src/PayLink.Api/Modules/Billers/Gateways/ElectroCoGatewayV2.cs` | The v2 adapter: v2 wire format, piasters conversion, signing. Same `IBillerGateway`, same returned types. |
| `src/PayLink.Api/Modules/Billers/ElectroCoGatewaySelector.cs` | Chooses v1 or v2 from configuration, so `Program.cs` stays one line and nothing else knows the version. |
| `tests/PayLink.Api.Tests/Billers/ElectroCoV2GatewayTests.cs` | 15 tests: v2 inquiry and payment, the conversion both ways, the signature, a rejected signature, the selector, and v1 unchanged. |
| `ELECTROCO-V2-CHANGES.md` | This report. |

## Files changed

| File | Why |
|---|---|
| `src/PayLink.Api/Program.cs` | The ElectroCo registration now goes through `ElectroCoGatewaySelector` with the version and key from configuration. |
| `src/PayLink.Api/appsettings.json` | Added `Billers:ElectroCoVersion` (default `v1`) and `Billers:ElectroCoSigningKey`. |
| `mocks/BillerMock/Program.cs` | Serves v2 alongside v1: `/electroco/v2/bill-inquiry` and `/electroco/v2/settle`, verifying the signature and answering 401 when it is missing or wrong. v1 endpoints untouched. |

## What did not change (the point of the change request)

No file outside `Modules/Billers` (plus the one registration line in `Program.cs`, the two settings, the
mock and the new tests) was touched. In particular:

- `PaymentService` and `Payment` are untouched: they still call `IBillerGateway.PayAsync(account, amount, reference)`
  with pounds and receive a `BillPaymentResult`.
- `Wallet`, `Fees`, `Fraud`, `Notifications`, `Audit`, `Reconciliation` and every controller are untouched.
- The v1 adapter and its tests are untouched, and the suite still covers the v1 format.

## How to demo it

1. In `appsettings.json` set `"ElectroCoVersion": "v2"` and keep `Billers:BaseUrl` pointing at the mock.
2. Start the mock (`dotnet run --project mocks/BillerMock`) and the API.
3. `POST /api/billers/inquiry` for the ElectroCo service, then `POST /api/payments`: both work exactly as
   before from the client's side. The difference is only on the wire between PayLink and ElectroCo.
4. Prove the signature is real: call the mock directly without the headers.

```bash
curl -i "http://localhost:5099/electroco/v2/bill-inquiry?meter=123456"
# HTTP/1.1 401 Unauthorized, {"error":"invalid or missing signature"}
```

5. Set `"ElectroCoVersion": "v1"` again: the same flows work against the old endpoints and nothing else
   in the system changes.

## Verified

- `dotnet build src/PayLink.Api/PayLink.Api.sln`: 0 warnings, 0 errors.
- `dotnet test src/PayLink.Api/PayLink.Api.sln`: 209 passed, 3 skipped (the SQL Server tests).
- Manual check against the running mock: signed v2 inquiry `200` with `amountDuePiasters: 10000`, unsigned
  `401`, wrong signature `401`, signed v2 settle `200` with `accepted: true` and `amountPiasters: 10250`,
  and the v1 inquiry still `200` with the old field names.

## Known limitation

The signature covers the timestamp, method, path with query and body. It does not include a replay window
check on the PayLink side (the mock accepts any timestamp); a real biller would reject an old timestamp,
and that is a one-line check in `HasValidSignature` in the mock and a retry policy in the adapter.
