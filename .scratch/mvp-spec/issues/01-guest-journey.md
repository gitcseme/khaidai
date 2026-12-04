# Guest journey

Type: prototype
Status: resolved
Blocked by: —
Map: [Khaidai MVP spec](../map.md)

## Question

What does the Guest experience look like screen by screen, from scanning a Table's QR code through browsing the Menu, building a Cart, submitting a Round, seeing the ETA, adding later Rounds, and requesting the Bill? How do several phones at one Table see the shared Order? Produce a rough clickable or sketched prototype to react to, mobile-first.

## Answer

Prototype: `prototype/guest-journey-prototype.html` on the branch `prototype/guest-journey` (pushed, never merged). Open the file in a browser and use `?variant=A`. Variants B (photo feed with a status banner) and C (Table board first) were rejected.

**Layout: bottom tabs Menu · Order · Bill** (variant A), mobile-first at 360 px.

- **Menu:** sticky Category chips. Each row shows a thumbnail, name, short description, serves-N, tags, price and "+ Add". Tapping a row opens the Menu Item's detail page. A Bangla/English toggle sits in the header.
- **Menu Item detail page:** a swipeable gallery (the video first when there is one, then photos); name in the chosen language with the other language underneath; price; serves-N, spice/veg, "Popular today" and "Sold out today" labels; description; ingredients; "Your Table has already ordered N× of this"; a place for options (see Menu Item content); and a bottom bar with "Add to Cart" that turns into a quantity control and "Review Round".
- **Video is in the MVP.** The Restaurant uploads a short video per Menu Item. It is optional, and items that have one show a ▶ marker in the Menu. Because of the Guest device research, a video **never autoplays or preloads**. It plays only on tap, and its length and approximate size are shown on the poster frame before the tap.
- **Cart bar → Cart sheet → "Send Round to kitchen".** Sending takes the Guest to the Order tab.
- **Order tab:** every Round at the Table with who sent it, its status (Sending → Waiting for kitchen → Cooking · ~N min → Ready → Served, or Not sent → Retry) and its items. A Voided item stays on the list, crossed out as "removed by Staff".
- **Bill tab:** items, subtotal, service charge, VAT, a rounding line, the total, and "Ask for the Bill".

**Shared Order across phones (accepted as prototyped):**

1. **Every Cart is visible live to the whole Table**, but only its own Guest can change or send it. Other phones see each pick as it happens: a passing "Asha just picked Kacchi Biryani" strip, "Asha picked this" on the Menu row, and a **Picking now** section (marked not sent yet) above the sent Rounds on the Order tab. When a Guest reviews their own Cart, other Guests' Carts are folded into one line each ("Asha · 3 items picked"), and a tap shows the items.
2. Each Guest sends their own Round, even though everyone can see all the Carts. There is no "send everyone's picks"; Carts are never merged.
3. Every phone sees every Round, labelled with who sent it.
4. Anyone at the Table can ask for the Bill. Every phone then shows "Staff are coming". Payment happens at the counter.
5. A Void stays visible, crossed out, and every phone gets a notice.
6. Every phone is told when a Round is accepted (with its ETA countdown) and when it is ready.
7. The Bill shows subtotal, service charge, VAT and a visible rounding-down line.

**Copying picks ("me too"):** this works both on other Guests' unsent Carts (Picking now, or the folded lines in Cart review) and on sent Rounds. Each sent Round on the Order tab has "+ Me too" on every line and "Copy <Guest>'s picks to my Cart" for the whole Round. This works on your own earlier Rounds too. Copied items are added to the Guest's existing Cart, with Voided and sold-out items skipped. The Guest then lands back on the Menu to change the items or send them as their own new Round. The original Round is never touched. Copying from a Round is allowed only once the kitchen has received it, and not after the Bill is paid.

## Comments

- Amended by Staff workflow: **Served is dropped.** Round statuses are Sending → Waiting for kitchen → Cooking · ~N min → Ready, or Not sent → Retry. Ready is the last status. Rounds submitted by Staff are labelled "by Staff". After the Bill is paid, every phone shows the final Bill read-only ("Paid, thank you") until the Guest leaves the page.
- Amended by Popularity signals: the label is **"Popular"** (rolling 7 days), not "Popular today". There is also a **"Recommended"** badge picked by the Manager, and a "Popular" chip comes first in the Category chips.
- Amended by QR abuse: after scanning, a Guest **enters the 4-digit Table Code** (told to them by Staff) before they can join the Order. A phone that has entered it stays joined until the Order closes. Up to 15 phones per Order; spam limits apply.
- Amended by Restaurant finder and Plan screens: a chosen Plan can put **disabled lines** in a Guest's Cart: Sold Out items and items outside their Serving Hours stay greyed with their reason, are never sent with a Round, and don't count in the Cart total. "Choose Plan" pops up right after the Table Code when this phone has opened a Plan for the Restaurant, and stays as a button on the Menu.
- Amended by Call Waiter and Table messages: a **"Call Waiter" bell** in the header on every tab (one tap, one open call per Table, shows "Waiter called by <Guest>" then "A waiter is coming"). **Table Messages** from the Restaurant appear as a banner on every phone at the Table and stay in the Order tab's timeline; Guests can't reply.
