# 21: Restaurant profile, Go live and the public page

**What to build:** A Restaurant sets up its profile and opens to Guests, and its public page can be found and shared. See the spec's "Restaurant, Tables and Go live" and "Plan and finder".

**Blocked by:** 05 Menu editor and the bilingual Guest Menu

**Status:** ready-for-agent

- [ ] Profile: Area (from the list), address, phone, opening-hours text, logo, cover photo
- [ ] Khaidai Admin maintains the Area list (city › area) and is the only one who can change a slug
- [ ] Owner or Manager flips Go live; before it (or while Khaidai Admin has taken the Restaurant offline), QR codes and the public link show "Opening soon"
- [ ] A deleted Table's QR shows "This table no longer exists"
- [ ] Server-rendered public page at `khaidai.app/r/<slug>`: cover, logo, names in both languages, area and address, opening hours, tap-to-call, then the same Menu as at the Table, with link-preview metadata
- [ ] From a distance the Menu shows a "Planning from a distance · nothing is sent to the kitchen" strip and no "+ Add"
