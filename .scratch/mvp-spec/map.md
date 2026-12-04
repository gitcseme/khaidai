# Khaidai MVP spec

Label: wayfinder:map

## Destination

A build-ready spec for the Khaidai MVP: multi-tenant SaaS where Guests scan a Table's QR code, browse a rich Menu, submit Rounds to a shared Order, see an ETA, and request the Bill, while Staff receive Rounds and settle the Bill offline. Before the visit, a group can find a Restaurant and build a Plan together from home, then choose it at the Table, so the time spent choosing happens before they arrive. Done when nothing is left to decide before implementation slicing begins.

## Notes

- Domain: B2B SaaS for dine-in Restaurants; each Restaurant (one location) is a tenant. First market: Bangladesh; Menus in Bangla and English.
- Startup, no pilot Restaurant yet and no deadline. Real customer input may be added to the map later by the owner.
- Every grilling session also loads `domain-modeling`; keep `GLOSSARY.md` current and use its terms (Order = whole visit, Round = one submission). ADRs go in `docs/adr/`.
- Stack preferences: .NET backend (strong preference). Postgres is the leaning database but the choice is open and must be justified. React frontend; plain SPA vs Next.js is decided on project need, not taste.
- Planning only: tickets produce decisions, not code.

### Settled while charting

- Guests don't log in; every phone at a Table joins the same open Order, each with its own Cart.
- An Order is opened by the first Round and closed when Staff mark the Bill paid; Staff can also clear a Table manually, and idle open Orders get flagged.
- After a Round is submitted, Guests can only add more Rounds; only Staff can Void items.
- Payment is taken offline (cash or card at the counter).

### Settled while adding the Plan (2026-11-30)

The guiding goal: **making a Plan and choosing it must be easy.**

- **Restaurant finder:** Guests search Restaurants by name and filter by area. A Restaurant is listed once its Menu is published, and it can hide itself. Each Restaurant also has its own public Menu link to share on Facebook, Google Maps and posters. Opening a Restaurant shows the same Menu Guests see at the Table.
- **One Guest app:** scanning a QR code puts you at a Table; coming in through the finder or a link means browsing from a distance. The screens are the same, except that from a distance the button adds to a Plan and nothing can be sent to the kitchen.
- **Plan:** someone taps Plan on a Restaurant, names the Plan, and gets a Plan URL. No sign-in. Everyone who opens the URL enters a display name and gets their own Cart. Every Cart is visible live to the whole group, "me too" works, and changes save themselves (the last change wins). There is no "send" in a Plan.
- **Lifetime:** a Plan is available for 30 days from its last change, and shows the date it will be deleted.
- **At the Table:** after the QR scan, "Choose Plan" lists the Plans for this Restaurant that this phone has opened, or takes a Plan URL or Plan Code (added by QR abuse). The whole Plan lands in the chooser's Cart, with each line keeping the name of who picked it, and is sent as one Round as usual. It uses current prices, shows Sold Out items and items outside their Serving Hours as disabled lines that are never sent, leaves out removed items, and shows one summary of what changed (amended by Restaurant finder and Plan screens). A Plan is copied into the Table, not used up, so it can be chosen again. A Plan for another Restaurant can't be chosen.
- The Restaurant sees nothing of a Plan until a Round is sent from the Table.

## Decisions so far

<!-- one line per closed ticket: [title](issues/NN-slug.md): gist -->

- [Guest devices and networks in Bangladesh](issues/08-guest-devices-bangladesh.md): Android/Chrome on 360 px budget phones over flaky 4G, no Wi-Fi assumed; tight page-weight budget, and Rounds must survive retries and dropped connections.
- [Bill rules in Bangladesh](issues/04-bill-rules-bangladesh.md): VAT is set per Restaurant (5%, or 15% for 3-star+ hotels and bars, or none); service charge is taxed; amounts are kept in poisha; the layout follows Mushak-6.3, but the Khaidai Bill isn't the official VAT receipt, which comes from NBR-approved fiscal software.
- [Guest journey](issues/01-guest-journey.md): bottom tabs Menu · Order · Bill; each Menu Item has a detail page with photos and a Restaurant-uploaded video that plays only on tap; every Cart is visible live to the whole Table, but each Guest sends their own Round; Guests can copy another Guest's picks ("me too") into their own Cart.
- [Staff workflow](issues/02-staff-workflow.md): a web app with Kitchen, Cashier and Manager Roles and personal PIN accounts; Rounds arrive live with a repeating sound and are escalated if not Accepted in 3 minutes; Kitchen Accepts with a preset ETA and marks Ready (Served dropped); changes are only Void plus a new Round; Bills are paid by one or more cash or card Payments and get their gapless number when paid; Clear Table is Manager only.
- [Menu Item content model](issues/03-menu-item-content.md): Bangla and English text with fallback; whole-taka prices (the Bill stays exact in poisha) frozen on each sent line; flat Option Groups that can add to the price, plus a 100-character note per line; a fixed tag list; Khaidai Admin sets photo and video limits per Restaurant; Sold Out, Hidden, and Serving Hours per Category.
- [Popularity signals](issues/05-popularity-signals.md): two signals only. Popular is the top 5 Menu Items by distinct paid Orders over a rolling 7 days, each needing at least 5 Orders, with Voids, Clear Table and Plans not counted. Recommended is picked by a Manager (up to 5). Both show as badges and a "Popular" chip first in the Category chips. No ratings.
- [QR abuse](issues/06-qr-abuse.md): every phone must enter the Table's 4-digit Table Code, which Staff tell the Guests. It is always on, changes when the Order closes, and has a guessing limit. Each Plan gets a 6-character Plan Code that works only at its Restaurant. Spam limits per phone and per Order; Staff can remove a phone from an Order.
- [Restaurant onboarding](issues/07-restaurant-onboarding.md): Khaidai Admin creates each Restaurant and its first Owner (no self-serve) and may enter the Menu for it; one Go live switch; a new Owner Role sees sales history and reports; Staff choose their own PIN at first sign-in and Managers clear forgotten ones; permanent Table QR codes printed from a PDF; a fixed Area list; public link `khaidai.app/r/<slug>`.
- [Architecture and stack](issues/09-architecture-and-stack.md): a .NET modular monolith plus a worker; Postgres with one shared schema (RestaurantId, EF filters, RLS); SignalR (push a hint, reload the state); Next.js Guest app and a Vite Staff SPA; ffmpeg video (now 15 s max) to a CDN; a Kitchen PWA with Start shift; Staff PIN from any device with escalating lockouts; Admin with TOTP; anonymous device tokens; Hangfire. Hosting left open.
- [Restaurant finder and Plan screens](issues/10-restaurant-finder-and-plan-screens.md): variant A, a Plan tab like the Table's Cart. Finder by name and area chips; the first "+ Plan" starts the Plan, then the share sheet with the Plan Code shown large; per-person sections with "Me too", each person's own total without VAT, and one estimated Bill for the whole Plan. "Choose Plan" pops up after the Table Code; Sold Out and out-of-hours items land as disabled lines, never sent.
- [Owner reports](issues/11-owner-reports.md): kept minimal. The Owner sees a list of Orders by the calendar day they were completed (Today, Yesterday, or a date range), each tapping through to its Bill, with only a count and sum on top. Today also shows Orders in progress, and Cleared Tables are marked and left out of the sum. The Manager sees Today only.

## Not yet specified

- Guest notifications when the app isn't open, and a "call Staff" button that replaces waving at a waiter. In-app notices for Round accepted, ready and Voided are settled by Guest journey.
- Subscription pricing for Restaurants. The spec may only need to know that it exists. The photo and video limits Khaidai Admin sets for each Restaurant (Menu Item content model) will probably follow subscription tiers.
- What else the Khaidai Admin back office does beyond what Restaurant onboarding settled (creating Restaurants and first Owners, slugs, media limits, the Area list, taking a Restaurant offline, editing a Menu on its behalf): support tools and viewing usage across Restaurants.
- Privacy and data retention for Order history.
- Richer Owner reports, once the owner decides what's needed: sales summaries by payment method, VAT and service charge; a cash-drawer close; an audit list of Voids, Discounts, Clear Tables and reopened Bills per Staff member; Menu Item sales; service figures (average Bill, busy hours, time to Accept); CSV export for the accountant. Deliberately left out of the MVP by Owner reports.
- Hosting: the cloud provider (leaning Azure), a region near Dhaka, object storage and CDN for media, and edge WAF and rate limiting. Left open on purpose by Architecture and stack, whose decisions hold on any provider.
- How Khaidai coexists with NBR's mandatory fiscal software (EFD/SDC/PKI POS): does Staff key Bills into it and record the challan number, should Khaidai seek NBR approval later, and which areas fall under the mandate? Raised by Bill rules in Bangladesh. It shapes Staff workflow and may pull part of the POS question back toward scope.
- "Near me" in the Restaurant finder, sorted by distance. It needs location permission and accurate coordinates for each Restaurant.
- Kitchen ticket printers and routing Rounds to stations (bar vs kitchen). The MVP is screen-only with one kitchen queue, but many kitchens may want paper. Raised by Staff workflow.
- How the finished MVP spec breaks into implementation slices. This is the hand-off step at the edge of the map.

## Out of scope

- Cross-restaurant discovery marketplace: searching foods across Restaurants, network-wide trending, and Restaurant ratings. Menu Item ratings are out too (Popularity signals). It needs many tenants first, so it's a later effort. (Finding one Restaurant by name or area was brought into scope with the Plan.)
- Pre-ordering: the kitchen cooking before arrival, timing food to an arrival time, booking a Table, or paying in advance. A Plan only moves the choosing before the visit.
- In-app payment (bKash, Nagad, cards). The MVP settles Bills offline.
- Integration with existing POS systems.
- Multi-branch chains. The MVP tenant is one location, but the model shouldn't rule chains out.
- Takeaway and delivery orders.
- Guest accounts and loyalty.
- Merging Orders from two Tables, splitting an Order, and splitting a Bill per Guest. The MVP only moves an Order to a free Table and records several Payments against one Bill (Staff workflow).
