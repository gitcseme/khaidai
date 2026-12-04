# 15: Manager actions on Orders and Bills

**What to build:** Managers and Cashiers handle the awkward cases: discounts, walk-outs, corrections, moving a group and removing a stranger's phone. See the spec's Billing and "Table Code and joining".

**Blocked by:** 14 Payments, Bill number and closing the Order; 12 Voids, Rounds by Staff, and copying from Rounds

**Status:** ready-for-agent

- [ ] Manager applies a Discount to the whole Bill (percentage or fixed, with a reason, PIN step-up); the Bill recalculates
- [ ] Manager Clears a Table: the Order closes without payment and without a Bill number, with a reason; the Table Code changes
- [ ] Manager reopens a paid Bill with a reason; it keeps its number
- [ ] Cashier or Manager moves an open Order to a free Table; the Guests' phones follow it
- [ ] Cashier or Manager removes a phone from an Order (PIN and reason); it can't rejoin that Order
- [ ] Manager generates a new Table Code mid-visit
