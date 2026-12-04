# 05: Menu editor and the bilingual Guest Menu

**What to build:** A Manager builds the Menu in the Staff app, and Guests at the Table see it in Bangla or English. Khaidai Admin can edit any Restaurant's Menu with the same editor. See the spec's Menu decisions.

**Blocked by:** 03 Khaidai Admin, Restaurants and tenant isolation

**Status:** ready-for-agent

- [ ] Categories with Bangla and English names, ordered by dragging
- [ ] Menu Items in one Category: name (required in at least one language), short and long description, ingredients, each in both languages; whole-taka price; optional serves-N (number or range); Hidden; ordered by dragging
- [ ] The Restaurant sets the default language; Guests get a Bangla/English toggle, and a missing language falls back to the other
- [ ] Guest Menu: sticky Category chips, rows with name, short description, serves-N, price and "+ Add", and a Menu Item detail page
- [ ] Hidden items never reach Guests
- [ ] Every Menu edit is recorded against who made it; Khaidai Admin can edit any Restaurant's Menu, recorded against them
