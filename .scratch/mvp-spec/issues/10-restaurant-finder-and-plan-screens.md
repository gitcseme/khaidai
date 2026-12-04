# Restaurant finder and Plan screens

Type: prototype
Status: resolved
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

## Answer

Resolved by prototype on 2026-12-04. Prototype: `prototype/plan-screens-prototype.html` on the branch `prototype/plan-screens` (pushed, never merged). Open it in a browser with `?variant=A`. Variants B (Plan hub first: create the Plan, then add dishes from a Menu picker) and C (dish-first: no Plan screen, who picked what on each Menu row, Plan in a drawer grouped by dish) were rejected.

**Chosen: variant A, the Plan tab.** The Plan works like the Table's Cart. Mobile-first at 360 px; from a distance everything is in the Plan colour, under a "Planning from a distance · nothing is sent to the kitchen" strip.

- **Restaurant finder:** a search box (Restaurant name, Bangla or English) with area chips from the fixed Area list ("All areas" first). Each result shows the logo, both names, the area, and its top Popular dish. Tapping opens the Restaurant page.
- **Restaurant page:** cover, logo, names in Bangla and English, area and address, opening hours (to read only), and tap-to-call, above the same Menu Guests see at the Table (Popular chip first, Category chips, Veg and No beef filters). Categories outside their Serving Hours are greyed but can still be added to a Plan, with a note saying so.
- **Starting a Plan:** each Menu row has "+ Plan". The first tap opens **Start a Plan**: a Plan name (prefilled, e.g. "Friday dinner at Star Kabab") and your display name, then "Start Plan and add <dish>". The share sheet opens straight after.
- **Share sheet:** the Plan URL, the **Plan Code** shown large, "Anyone with the link can add picks until <date>", and WhatsApp, Messenger and Copy link buttons. Share stays available from the Plan tab.
- **Bottom tabs Menu · Plan (count)** once you're in a Plan, plus a "Plan · N items · M people" bar on the Menu.
- **Plan tab:** the Plan name, Restaurant, people, Plan Code and "Available until <date> · changes save themselves". Below that, **one section per person** (you first): each line with its price; your lines have a quantity control; other people's lines have **"+ Me too"**, and each person has **"Copy all to mine"**. A strip shows live picks ("Asha just picked Borhani"), and Menu rows say "Asha picked this".
- **Totals:** each person's section shows the **plain total of their own picks, with no VAT or service charge**. Below everyone's picks is **one Estimated Bill for the whole Plan**, built like the Table's Bill: subtotal, service charge, VAT, rounding, estimated total, marked as today's prices only, with the real Bill made at the Table. There are no per-person shares of service charge or VAT (splitting a Bill per Guest is out of scope).
- **Opening a Plan URL:** a "Join '<Plan name>'" sheet says who is already picking, asks for a display name, and lands on the Plan tab.
- **At the Table:** scan → enter the **Table Code** (4 boxes and a number pad, with tries left shown) → the **Choose Plan** sheet pops up straight away when this phone has opened a Plan for this Restaurant. It lists those Plans (name, items, people) and has one box that takes a Plan Code or a Plan link, plus "Not now, I'll pick here". A "📋 Choose Plan" button stays on the Menu to choose later or again. A code for another Restaurant's Plan gets "That Plan is for <Restaurant>. It can only be chosen there."
- **"What changed" summary** after choosing: "'<Plan>' is in your Cart: N items picked by …, nothing is sent until you tap Send". It lists price changes and every item that can't be ordered now; then Review Cart. Each Cart line keeps "picked by <name>".

**Rule change: items that can't be ordered now are shown disabled, not skipped.** When a Plan is chosen, a Menu Item that is **Sold Out** or **outside its Serving Hours** still lands in the chooser's Cart as a **greyed-out line with its reason** ("Sold out today", "Served 7–11 am") and "won't be sent". It is never sent with a Round, it doesn't count in the Cart total, it can be removed, and it becomes active again if the item becomes available before sending. A Menu Item the Restaurant has **removed** can't be a line, so it appears only in the summary. This replaces "skips Sold Out or removed items" in the map's Notes.
