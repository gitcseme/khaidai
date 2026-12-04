# 13: The Bill on every phone, and Ask for the Bill

**What to build:** Every phone at the Table sees an exact, understandable Bill, and anyone can ask for it. See the spec's Billing decisions and its Further Notes for the three assumptions this ticket uses.

**Blocked by:** 09 One shared Order across phones

**Status:** ready-for-agent

- [ ] Managers set the VAT rate (5%, 15% or none), "prices include VAT", and the service-charge percentage
- [ ] Bill calculation in integer poisha: subtotal of non-Voided lines; service charge as its own line; VAT on subtotal − Discount + service charge, added or extracted (gross × R/(100+R)); total rounded down to whole taka with a visible rounding line
- [ ] Bill calculation is tested thoroughly at the API seam, including VAT included and excluded, 0% VAT and rounding
- [ ] The Bill tab shows items, subtotal, service charge, VAT, rounding and total
- [ ] "Ask for the Bill" from any phone lights up the Table for Waiter, Cashier and Manager; every phone shows "Staff are coming"
- [ ] Rounds can still be sent after asking for the Bill
