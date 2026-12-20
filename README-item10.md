# PayLink fix 10 — the ElectroCo v2 change request

Applies on top of fixes 1-8. Extract over the repo root. No migration.

## What this is

Brief section 2.4: field names change, amounts move from pounds to piasters, every request must be
signed, and only the ElectroCo integration may need to change.

- **v2 adapter:** `ElectroCoGatewayV2` implements the same `IBillerGateway` and returns the same
  `BillInquiry` / `BillPaymentResult`. `BillerId` stays `electroco`.
- **v2 wire format:** `GET /electroco/v2/bill-inquiry?meter=` with `meterNumber`, `customer`,
  `amountDuePiasters`, `state` (unpaid / settled / blocked), `note`; `POST /electroco/v2/settle` with
  `meterNumber`, `amountPiasters`, `paymentRef` and answering `accepted`, `providerRef`,
  `declineReason`.
- **Piasters:** integers on the wire, converted only in the adapter (`ToPiasters` / `FromPiasters`).
  350.00 EGP <-> 35000. Everything inside PayLink stays a decimal in pounds.
- **Signing:** `X-ElectroCo-Timestamp` and `X-ElectroCo-Signature`, HMAC-SHA256 hex over
  `timestamp\nMETHOD\npathAndQuery\nbody`. The key comes from `Billers:ElectroCoSigningKey`.
- **Switch:** `Billers:ElectroCoVersion` = `v1` (default) or `v2`, read by
  `ElectroCoGatewaySelector`; `Program.cs` registers whichever it returns.
- **Mock:** keeps `/electroco/*` as v1 and adds `/electroco/v2/*`, which answers 401 when the
  signature is missing or wrong.

## Files

New:
- src/PayLink.Api/Modules/Billers/Gateways/ElectroCoGatewayV2.cs
- src/PayLink.Api/Modules/Billers/ElectroCoGatewaySelector.cs
- tests/PayLink.Api.Tests/Billers/ElectroCoV2GatewayTests.cs
- ELECTROCO-V2-CHANGES.md (the changed-files report the brief asks for)

Changed:
- src/PayLink.Api/Program.cs (registration through the selector)
- src/PayLink.Api/appsettings.json (ElectroCoVersion, ElectroCoSigningKey)
- mocks/BillerMock/Program.cs (v2 endpoints and the signature check)

## Tests added (15)

v2 inquiry reads the renamed fields and converts piasters; settled state maps to already paid; blocked
meter throws; v2 pay sends piasters and a signature that matches the canonical string; the inquiry is
signed too; a 401 from the biller is a loud failure; a decline maps to a failed result; pounds to
piasters exact for four values; piasters to pounds exact; the selector defaults to v1 and switches to v2
including "V2"; and v1 still speaks the old format and path with no signature header.

## Result

`dotnet build` 0 warnings; `dotnet test` 209 passed / 3 skipped.
Manual check against the running mock: signed v2 inquiry 200, unsigned 401, wrong signature 401, signed
v2 settle 200 with amountPiasters 10250, v1 inquiry still 200 with the old fields.

## Not verified

- The full API against a real SQL Server with v2 switched on (no SQL Server here); the gateway itself
  is tested against a stubbed handler and the mock was checked with curl.
- Replay-window rejection of an old timestamp: the signature covers the timestamp, but neither side
  rejects an old one yet.
