# 24: Choosing a Plan at the Table

**What to build:** At the Table, one Guest chooses the group's Plan and it lands in their Cart, ready to send as one Round. See the spec's "Plan and finder".

**Blocked by:** 23 Plans from a distance; 07 Tags, filters, Sold Out, Serving Hours and Recommended; 09 One shared Order across phones

**Status:** ready-for-agent

- [ ] After the Table Code, "Choose Plan" pops up when this phone has opened a Plan for this Restaurant, listing them (name, items, people); a "Choose Plan" button stays on the Menu
- [ ] One box accepts a Plan Code or a Plan link; another Restaurant's Plan is refused with "That Plan is for <Restaurant>. It can only be chosen there."
- [ ] Every person's lines land in the chooser's Cart, marked "picked by <name>", at current prices
- [ ] Sold Out items and items outside Serving Hours land as disabled lines with their reason: never sent, not in the total, removable, re-enabled if the item becomes available before sending
- [ ] Removed Menu Items are left out
- [ ] A "what changed" summary lists price changes, disabled items and removed items
- [ ] The Plan is not used up and can be chosen again
