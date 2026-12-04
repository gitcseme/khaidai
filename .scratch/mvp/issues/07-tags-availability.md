# 07: Tags, filters, Sold Out, Serving Hours and Recommended

**What to build:** Guests can tell what they can eat and order right now: tags and filters, Sold Out, Serving Hours, and the Manager's Recommended picks. See the spec's Menu and "Popular and Recommended".

**Blocked by:** 05 Menu editor and the bilingual Guest Menu

**Status:** ready-for-agent

- [ ] Fixed tag list: Vegetarian, Contains beef, Contains seafood, Contains nuts, spice level 0–3; shown on rows and detail pages
- [ ] Guest filters: Vegetarian and "No beef"
- [ ] Kitchen (and Manager) mark a Menu Item Sold Out and back; Guests see it greyed "Sold out today" and can't add it
- [ ] Sold Out resets automatically at each Restaurant's business-day cut-off (default 04:00), as a scheduled job tested by moving the clock
- [ ] Serving Hours per Category; outside them, items are greyed "available from <time>" and can't be added at the Table
- [ ] Managers pick up to 5 Recommended Menu Items; a Recommended badge shows on rows and detail pages
