# Popularity signals

Type: grilling
Status: resolved
Blocked by: 03
Map: [Khaidai MVP spec](../map.md)

## Question

What exactly do "most ordered today", "best item", and "people love this" mean within one Restaurant? Which time windows, counted by Round items or by Orders, how Voids count, what to show when there is little data, and whether Guests can rate Menu Items in the MVP.

## Comments

- From adding the Plan: decide whether picks in a Plan count toward popularity. My default is no: only Round items sent from a Table count, because Plans are intentions, not orders.

## Answer

Resolved by grilling. New terms (Popular, Recommended) are in `GLOSSARY.md`.

**Two signals, and no ratings.**
- **Popular** is calculated from what Tables order.
- **Recommended** is picked by hand by a Manager, up to 5 Menu Items (e.g. "Chef's special").

"Best item" and "people love this" are dropped. Guests can't rate Menu Items in the MVP, so Menu Item ratings join Restaurant ratings out of scope.

**How Popular is counted.** Within one Restaurant, over a **rolling 7 days**:
- An item scores the **number of distinct Orders** that included it, so one Table ordering 12 naan counts once.
- Only **paid** Orders count, and only lines that weren't Voided.
- Orders closed by Clear Table and Plans never count.
- The **top 5** Menu Items are Popular, provided each appears in **at least 5** Orders. If nothing qualifies, nothing is shown.
- Hidden items are never Popular. Sold Out items keep the label, greyed out.

The label is **"Popular"**, not "Popular today" (this amends the Guest journey).

**Where Guests see it.** A Popular badge and a Recommended badge on the Menu row and on the detail page. A **"Popular" chip comes first** in the Category chips, listing the Popular and the Recommended items, each marked. This applies both at the Table and when browsing from a distance for a Plan. "Your Table has already ordered N× of this" (from the Guest journey) is unchanged.
