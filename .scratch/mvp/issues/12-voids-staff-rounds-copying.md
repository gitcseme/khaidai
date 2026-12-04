# 12: Voids, Rounds by Staff, and copying from Rounds

**What to build:** Staff correct Orders with Voids and send Rounds for Guests without a phone; Guests reorder by copying from sent Rounds. See the spec's "Cart, Round and Order".

**Blocked by:** 09 One shared Order across phones; 10 Kitchen: Accept, ETA, Ready

**Status:** ready-for-agent

- [ ] Kitchen, Cashier and Manager Void any item before the Bill is paid, with a reason from the fixed list and PIN step-up, recorded against them
- [ ] A Voided item stays on every phone crossed out as "removed by Staff", with a notice on every phone
- [ ] Waiter, Cashier and Manager submit a Round to a Table from the Staff app; Guests see it labelled "by Staff"
- [ ] "+ Me too" on every line of a sent Round and "Copy <Guest>'s picks to my Cart" for a whole Round, including my own
- [ ] Copying skips Voided and Sold Out items, lands back on the Menu, and is allowed only once the kitchen has received the Round and before the Bill is paid
