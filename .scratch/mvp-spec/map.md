# Khaidai MVP spec

Label: wayfinder:map

## Destination

A build-ready spec for the Khaidai MVP: multi-tenant SaaS where Guests scan a Table's QR code, browse a rich Menu, submit Rounds to a shared Order, see an ETA, and request the Bill, while Staff receive Rounds and settle the Bill offline. Done when nothing is left to decide before implementation slicing begins.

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

## Decisions so far

<!-- one line per closed ticket: [title](issues/NN-slug.md): gist -->

- [Guest devices and networks in Bangladesh](issues/08-guest-devices-bangladesh.md): Android/Chrome on 360 px budget phones over flaky 4G, no Wi-Fi assumed; tight page-weight budget, and Rounds must survive retries and dropped connections.
- [Bill rules in Bangladesh](issues/04-bill-rules-bangladesh.md): VAT is set per Restaurant (5%, or 15% for 3-star+ hotels and bars, or none); service charge is taxed; amounts are kept in poisha; the layout follows Mushak-6.3, but the Khaidai Bill isn't the official VAT receipt, which comes from NBR-approved fiscal software.
- [Guest journey](issues/01-guest-journey.md): bottom tabs Menu · Order · Bill; each Menu Item has a detail page with photos and a Restaurant-uploaded video that plays only on tap; every Cart is visible live to the whole Table, but each Guest sends their own Round; Guests can copy another Guest's picks ("me too") into their own Cart.
- [Staff workflow](issues/02-staff-workflow.md): a web app with Kitchen, Cashier and Manager Roles and personal PIN accounts; Rounds arrive live with a repeating sound and are escalated if not Accepted in 3 minutes; Kitchen Accepts with a preset ETA and marks Ready (Served dropped); changes are only Void plus a new Round; Bills are paid by one or more cash or card Payments and get their gapless number when paid; Clear Table is Manager only.

## Not yet specified

- Guest notifications when the app isn't open, and a "call Staff" button that replaces waving at a waiter. In-app notices for Round accepted, ready and Voided are settled by Guest journey.
- Staff-side reporting beyond popularity, such as daily sales or Table turnover.
- Subscription pricing for Restaurants. The spec may only need to know that it exists.
- Privacy and data retention for Order history.
- How Khaidai coexists with NBR's mandatory fiscal software (EFD/SDC/PKI POS): does Staff key Bills into it and record the challan number, should Khaidai seek NBR approval later, and which areas fall under the mandate? Raised by Bill rules in Bangladesh. It shapes Staff workflow and may pull part of the POS question back toward scope.
- Kitchen ticket printers and routing Rounds to stations (bar vs kitchen). The MVP is screen-only with one kitchen queue, but many kitchens may want paper. Raised by Staff workflow.
- How the finished MVP spec breaks into implementation slices. This is the hand-off step at the edge of the map.

## Out of scope

- Cross-restaurant discovery marketplace: searching foods and Restaurants, and network-wide trending. It needs many tenants first, so it's a later effort.
- In-app payment (bKash, Nagad, cards). The MVP settles Bills offline.
- Integration with existing POS systems.
- Multi-branch chains. The MVP tenant is one location, but the model shouldn't rule chains out.
- Takeaway and delivery orders.
- Guest accounts and loyalty.
- Merging Orders from two Tables, splitting an Order, and splitting a Bill per Guest. The MVP only moves an Order to a free Table and records several Payments against one Bill (Staff workflow).
