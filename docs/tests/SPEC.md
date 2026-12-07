markdown
# SPEC.md — PayLink · Wallet Slice v1

PL = PayLink wallet rule. Every test names the rule it checks.

- PL-01  A top-up of amount A increases the balance by exactly A.
- PL-02  Every successful balance change writes exactly one LedgerEntry. One change = one entry.
- PL-03  A LedgerEntry stores: amount, entry type, currency, reference (optional), created at. There is no free-text reason field.
- PL-04  Any amount <= 0 is rejected before any change, and no ledger row is written. (The current code returns 500; the rule says 400 — the code is wrong.)
- PL-05  One wallet per user. Attempting to create a second wallet for the same user is rejected.
- PL-06  Invariant: balance = net sum of that wallet's ledger entries. A mismatch is a bug.
- PL-07  Hold moves funds from available to held without changing the balance. Release returns them. Capture turns the hold into a real debit and writes the entry.
- PL-08  The ledger is append-only: no update and no delete on an entry.
- PL-09  v1 is EGP only; every entry's currency is "EGP".
- PL-10  An unknown user returns 404. In Development, a request without X-User-Id returns 401
