# Restaurant finder and Plan screens

Type: prototype
Status: open
Blocked by: —
Map: [Khaidai MVP spec](../map.md)

## Question

What do the screens for planning before the visit look like, mobile-first at 360 px, building on the Guest journey prototype (variant A)? Cover:
- the Restaurant finder: search by name, area filter, results list, and a Restaurant's page (what it shows besides the Menu);
- browsing a Menu from a distance, with "Add to Plan" instead of "Add to Cart";
- creating a Plan: naming it, getting and sharing the Plan URL (Messenger / WhatsApp);
- opening a Plan URL: entering a display name, everyone's Carts live, "me too", the "available until" date;
- "Choose Plan" at the Table: the list of remembered Plans, opening a Plan URL, and the "what changed" summary as the picks land in the chooser's Cart.

The rules are settled in the map's Notes ("Settled while adding the Plan"). This ticket decides how it looks and how easy it feels; the goal is that making and choosing a Plan is effortless.

## Comments

- From Menu Item content model: Cart lines in a Plan carry Options (e.g. Portion: Full) and an optional note, just as at the Table. Categories outside their Serving Hours are shown greyed out, not hidden, so a group can plan breakfast the night before. Menu filters: Vegetarian and "No beef".
- From Popularity signals: the "Popular" chip (the Popular and Recommended items) comes first in the Category chips. It's especially useful when a group plans from home.
- From QR abuse: making a Plan gives a **6-character Plan Code** (e.g. `K7M2QX`) alongside the URL; show it prominently so it's easy to remember. At the Table the order is: scan → **enter the Table Code** → "Choose Plan" (remembered Plans, type a Plan Code, or the link). Design the Table Code screen too; it's the first thing every Guest sees after scanning.
- From Restaurant onboarding: the finder's area filter uses a **fixed Area list** (city › area, e.g. Dhaka › Dhanmondi). The Restaurant page shows the name in Bangla and English, a logo, a cover photo, the address, a tap-to-call phone number, and opening hours (to read only), above the Menu. A Restaurant that hasn't gone live shows "Opening soon" on its link and QR codes.
- From Architecture and stack: the Guest app is **Next.js, server-rendered**, so the Restaurant page and Menu are real HTML for search and link previews; design for a small first load. Live Carts in a Plan use the same "push a hint, reload the state" sync as a Table. Videos are at most **15 s**.
