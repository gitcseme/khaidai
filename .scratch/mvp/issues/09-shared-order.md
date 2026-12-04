# 09: One shared Order across phones

**What to build:** Every phone at a Table shares one Order: Guests pick a display name, see each other's Carts live, copy picks with "me too", and follow every Round on the Order tab. Follows variant A of the Guest journey prototype (branch `prototype/guest-journey`).

**Blocked by:** 08 Tables, QR cards and the Table Code

**Status:** ready-for-agent

- [ ] Guests choose a display name when they join
- [ ] Bottom tabs Menu · Order · Bill (Bill tab filled in later)
- [ ] Each phone's Cart is kept on the phone and published live to the Table: "Asha just picked …" strip, "Asha picked this" on Menu rows, "Picking now" on the Order tab; only its own phone can change or send it
- [ ] Cart review folds other Guests' Carts into one line each, which open on tap
- [ ] "Me too" copies another Guest's unsent line, with its Options, into my Cart
- [ ] The Order tab lists every Round with who sent it, its items and its status
- [ ] The detail page shows "Your Table has already ordered N× of this"
