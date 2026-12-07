markdown

# SPEC.md — PayLink · Wallet slice v1

PL = PayLink wallet rule. كل تست بيشاور على واحد من دول.

- PL-01 Top-up بمبلغ A بيزود الـ balance بـ A بالظبط.
- PL-02 كل تغيير ناجح في الـ balance بيكتب LedgerEntry واحدة بالظبط. تغيير واحد = entry واحدة.
- PL-03 الـ LedgerEntry بتخزن: amount, entry type, currency, reference (اختياري), created at. مفيش reason نصي حر.
- PL-04 أي مبلغ <= 0 بيترفض قبل أي تغيير، ومفيش أي سطر بيتكتب في الـ ledger. (الكود حاليًا بيرجع 500؛ القاعدة بتقول 400 — الكود هو الغلط.)
- PL-05 Wallet واحدة لكل user. محاولة إنشاء wallet تانية لنفس الـ user بترفض.
- PL-06 الثابت: balance = صافي مجموع الـ ledger entries بتاعته. لو اختلفوا، فيه bug.
- PL-07 Hold بينقل المبلغ من available لـ held من غير ما يغيّر الـ balance. Release بيرجّعه. Capture بيحوّل الـ hold لخصم حقيقي ويكتب الـ entry.
- PL-08 الـ ledger append-only: مفيش update ولا delete على entry.
- PL-09 v1 بالجنيه المصري بس؛ كل entry الـ currency بتاعتها EGP.
- PL-10 user مش موجود → 404. وفي dev، request من غير X-User-Id → 401.
