# 14: Payments, Bill number and closing the Order

**What to build:** The Cashier settles the Bill and the visit ends cleanly for the Restaurant and the Guests. See the spec's Billing decisions.

**Blocked by:** 13 The Bill on every phone, and Ask for the Bill

**Status:** ready-for-agent

- [ ] Cashier records one or more Payments, each cash or card with an amount; the Bill is paid when they reach the total
- [ ] Optional VAT challan number; optional buyer name and BIN, required above Tk 25,000
- [ ] On payment the Bill gets a gapless serial number per Restaurant, assigned inside the paying transaction (tested under concurrent payments)
- [ ] The Bill maps onto the Mushak-6.3 fields but never calls itself Mushak-6.3
- [ ] Paying closes the Order, frees the Table and changes its Table Code
- [ ] Every phone shows the final Bill read-only ("Paid, thank you"); phones are unlinked, and a new scan starts a fresh Order
