# 25: Popular

**What to build:** Guests see which dishes other Tables really order. See the spec's "Popular and Recommended".

**Blocked by:** 07 Tags, filters, Sold Out, Serving Hours and Recommended; 14 Payments, Bill number and closing the Order

**Status:** ready-for-agent

- [ ] An hourly job per Restaurant: over a rolling 7 days, score = distinct paid Orders with a non-Voided line of the item; Cleared Orders and Plans don't count
- [ ] Top 5 Menu Items with at least 5 Orders each are Popular; Hidden items never qualify; Sold Out items keep the badge, greyed
- [ ] Popular badge on Menu rows and detail pages
- [ ] A "Popular" chip comes first in the Category chips, listing Popular and Recommended items, each marked, at the Table and from a distance
- [ ] Finder results show each Restaurant's top Popular dish
- [ ] Counting rules tested by moving the clock
