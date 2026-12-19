# BillerMock

A small stand-in for the four external billers from the brief (US-15). It exists so the four
gateways in `src/PayLink.Api/Modules/Billers/Gateways/` make a real HTTP call and really translate
a response, instead of returning a hardcoded object.

One ASP.NET Core app, four protocols. Nothing here is part of the PayLink API.

## Run it

```
dotnet run --project mocks/BillerMock
```

It listens on `http://localhost:5099`, which is the default `Billers:BaseUrl` in
`appsettings.json`, so the API works with `dotnet run` and no extra setup.

Under docker compose it is the `biller-mock` service on port 8080, and the API reaches it as
`http://biller-mock:8080`.

## Protocols

| Biller | Protocol | Inquiry | Pay |
|---|---|---|---|
| ElectroCo | JSON | `GET /electroco/inquiry?account=` | `POST /electroco/pay` with JSON `{ "account", "amount", "reference" }` |
| AquaCo | XML | `GET /aquaco/inquiry?account=` | `POST /aquaco/pay` with XML `<BillPayment><Account/><Amount/><Reference/></BillPayment>` |
| TopUpNet | pipe-delimited text | `GET /topupnet/inquiry?account=` | `POST /topupnet/pay` with text `account\|amount\|reference` |
| NetCo | CSV with a header row | `GET /netco/inquiry?account=` | `POST /netco/pay` with CSV `account,amount,reference` |

Response shapes:

- ElectroCo inquiry: `{ "account", "customerName", "amount", "alreadyPaid", "status", "reason" }`,
  where `status` is `outstanding`, `paid` or `refused`.
  Pay: `{ "success", "billerReference", "reason" }`.
- AquaCo inquiry: `<BillInquiry><Account/><Customer/><Amount/><AlreadyPaid/><Status/><Reason/></BillInquiry>`.
  Pay: `<BillPayment><Success/><Reference/><Reason/></BillPayment>`.
- TopUpNet inquiry: `topupnet|<account>|<amount>|<status>` with status `0` outstanding,
  `1` already paid, `2` refused. Pay: `topupnet|<account>|OK|<reference>` or
  `topupnet|<account>|FAIL|<reason>`.
- NetCo inquiry: header `account,customer,amount,status` then one row. Pay: header
  `account,success,reference,reason` then one row.

## Deterministic fixtures

The same account always gets the same answer, so the demo repeats:

- account starting with `000` -> already paid (a payment is refused)
- account starting with `9` -> refused
- anything else -> an outstanding bill

Amounts are fixed per biller: ElectroCo 100, AquaCo 150, TopUpNet 75, NetCo 200 (EGP).
