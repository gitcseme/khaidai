# Owner reports

Type: grilling
Status: resolved
Blocked by: 07
Map: [Khaidai MVP spec](../map.md)

## Question

What sales history and reports does a Restaurant's Owner see in the MVP, and what does a Manager's "today's sales" summary contain? Consider daily, weekly and monthly sales; totals by Payment method (cash or card); VAT and service charge collected; Discounts, Voids and Clear Tables with their reasons and who did them; Table turnover; best-selling Menu Items; date ranges; and whether anything can be exported (for example, for the accountant or to key into NBR fiscal software).

## Comments

- From Restaurant onboarding: the **Owner** Role exists so that sales history and reports are visible to the Owner only. Managers see just today's sales summary, enough to close the cash drawer. Every Void, Discount, Clear Table and reopened Bill is recorded against a named Staff member (Staff workflow), so these can be reported per person.
- Related fog on the map: how Khaidai coexists with NBR fiscal software, which may affect what an export needs.

## Answer

Resolved by grilling on 2026-12-05. **Kept deliberately simple for the MVP:** the owner hasn't decided which richer reports are needed yet, so the MVP has only a list of Orders by date. The rest is fog on the map ("Richer Owner reports").

- **Which day an Order belongs to:** the **calendar day it was completed** (its Bill paid), midnight to midnight, Bangladesh time. Reports don't use the business-day cut-off; the 04:00 cut-off only resets Sold Out items (Staff workflow).
- **Owner's Orders list:** pick **Today, Yesterday, or a date range**. One row per Order: time completed, Table, Bill number, total, and how it was paid (cash and/or card). Tapping a row opens that Order's Bill with its items. At the top: only the **number of Orders and the sum of their totals**.
- **Today, live:** Today also lists Orders that are still open, marked **"In progress"** with their running total.
- **Cleared Tables:** an Order closed by Clear Table appears marked **"Cleared, not paid"** and is left out of the sum.
- **Manager:** sees the same list for **Today only**. Only the Owner can pick other dates.

Not in the MVP (no decision yet, see the map's fog): sales summaries by payment method and tax, cash-drawer close, the audit list of Voids, Discounts, Clear Tables and reopened Bills, Menu Item sales, service figures, and exports.
