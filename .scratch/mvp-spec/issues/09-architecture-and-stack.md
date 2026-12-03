# Architecture and stack

Type: grilling
Status: resolved
Blocked by: 01, 02, 08
Map: [Khaidai MVP spec](../map.md)

## Question

What is the MVP architecture? With a .NET backend as a given: which database (Postgres is the leaning, choice must be justified), how tenants are isolated, how Rounds reach Staff in real time (e.g. SignalR vs polling), how Menu photos are stored and served, which frontend framework (React SPA vs Next.js, decided on need such as SEO or page weight), and where it is hosted.

## Comments

- From Guest journey: **Menu Item video is in the MVP.** Restaurants upload it, and Guests on budget phones over patchy 4G play it only when they tap. The architecture must cover video upload, compression into small mobile versions, a poster frame, and serving from a CDN, as well as photos. Every phone at a Table also needs live updates: Round status, ETA, Voids, Bill requested, and "picking now".
- From Staff workflow: the Staff side is a web app on tablets, phones and PCs. Kitchen alerts must make **sound reliably on a shared, always-on tablet**: think about screen wake lock, audio autoplay rules, and tabs in the background or a locked screen. Staff need a clear offline indicator, and Rounds that aren't Accepted within 3 minutes are escalated to the Manager. Auth: personal Staff accounts (phone number + PIN) with Roles, a shared device that stays signed in, and the PIN asked again for sensitive actions. The Bill number is a gapless serial per Restaurant, assigned at paid. Moving an Order to another Table must move the Guests' live connections with it.
- From adding the Plan: Restaurant pages and Menus are now **public and found through search engines and shared links** (Facebook, Google Maps). That gives a real reason to weigh server rendering and SEO (Next.js vs a plain SPA). Plans need live sync across phones, like a Table, plus anonymous Plan URLs that can't be guessed, deletion 30 days after the last change, and the finder's search by name and area.
- From Menu Item content model: there is a back office for **Khaidai Admin** across all Restaurants (media limits per Restaurant), separate from each Restaurant's Staff app. Prices are entered in whole taka, and Bill arithmetic is in poisha. A sent Round line must store its price, Options and note, so later Menu edits never change it. Video is at most 1 per Menu Item, up to 30 s, and only for Restaurants where it is allowed.
- From QR abuse: a 4-digit Table Code for each Table that changes whenever the Order closes. Wrong tries are limited per phone (5 tries, then 5 minutes), and a phone stays joined to the Order until it closes. 6-character Plan Codes, unique within a Restaurant. Spam limits: 1 Round per phone every 30 s, 30 lines per Round, a quantity of 20 per line, 15 phones per Order, 20 people per Plan. Staff can remove a phone from an Order.
- From Restaurant onboarding: there is **no SMS** anywhere. Staff choose their PIN at first sign-in, and an account without a PIN can be claimed for 24 hours. PINs are never readable (store only a hash); 5 wrong tries lock the account for 5 minutes. Owner is a fourth Role. There is a per-Restaurant **Go live** state, and the QR codes and public link show "Opening soon" until the Restaurant goes live. Table QR codes are permanent and printed from a server-made PDF. Photos are cropped and compressed in the browser, and video is trimmed to 30 s before upload. Khaidai Admin can edit any Restaurant's Menu, with every change recorded against who made it. The public slug is `khaidai.app/r/<slug>`. Areas come from a fixed list for the finder filter.

## Answer

Resolved by grilling on 2026-12-04. Hosting is deliberately left open (see the map's *Not yet specified*); everything below is written to hold on any provider.

**Shape.** One **modular monolith**: a single ASP.NET Core deployable with modules for Menu, Ordering (Order, Round, Cart), Billing, Plan, Staff and auth, Admin, and Media. A separate **worker** process from the same codebase runs background jobs and media processing, so ffmpeg never competes with the API for CPU. No microservices.

**Database: PostgreSQL** ([ADR 0001](../../../docs/adr/0001-postgres.md)). Relational and transactional data (Order → Rounds → lines → Bill → Payments); a gapless per-Restaurant Bill number via a locked counter row inside the paying transaction; `jsonb` for the frozen Option snapshot on each sent line; `pg_trgm` for finder search on Bangla and English names (no separate search engine); row-level security as a tenancy backstop; strong EF Core support (Npgsql); no licence cost.

**Tenancy** ([ADR 0002](../../../docs/adr/0002-shared-schema-tenancy.md)). One database, one schema. Every tenant-owned row carries `RestaurantId`; EF Core global query filters scope every query; Postgres RLS guards against a missed filter. Cross-tenant data (the finder, Plans, the Area list, Khaidai Admin views) lives in the same schema.

**Real time: SignalR** over WebSockets. Groups per Order, per Plan, and per Restaurant's Staff. Covers Rounds to the Kitchen; Round status, ETA, Voids and Bill requested to every phone at a Table; live Carts and "picking now"; Plan sync. The rule is **push a hint, reload the state**: on every (re)connect a client reloads full state over HTTP, so a dropped 4G connection never leaves a stale screen. Groups are keyed by Order, not Table, so moving an Order to another Table moves its live connections with it.

**Frontends** ([ADR 0003](../../../docs/adr/0003-two-frontends.md)).
- **Guest app: Next.js**, server-rendered: public Restaurant page and Menu (`khaidai.app/r/<slug>`), finder, Plans, the Table flow. Real HTML for search engines and Facebook/Google link previews, and a small first load on 360 px budget phones.
- **Staff app: React SPA (Vite)** for Kitchen, Cashier, Manager, Owner and Khaidai Admin, as areas behind sign-in.
- Both use one shared TypeScript API client against the .NET API.

**Media.** Photos are cropped and compressed in the browser; video is trimmed to **15 s max** (lowered from 30 s; Menu Item content model and Restaurant onboarding amended). Originals go to object storage; the worker runs **ffmpeg** to produce 360p and 480p H.264 MP4s, a poster frame and resized photo sizes; everything is served from a CDN. Plain MP4 with `preload="none"`, so nothing downloads until a Guest taps play. No managed video service. Which storage and CDN waits on hosting.

**Kitchen alerts.** The Staff app is an installable **PWA** with a full-screen Kitchen mode. A **Start shift** tap unlocks audio and takes a screen wake lock; a heartbeat shows a loud "offline" / "sound blocked" banner when either fails. The 3-minute escalation to the Manager runs on the server as the safety net. A native Android wrapper (TWA/Capacitor) is deferred.

**Staff sign-in** ([ADR 0004](../../../docs/adr/0004-staff-pin-sign-in-from-any-device.md)). Phone number + 4-digit PIN **from any device**, no device pairing. Server-side sessions in an httpOnly cookie (30-day sliding), so a shared device stays signed in. PIN step-up for sensitive actions (Void, Discount, Clear Table, reopening a Bill) grants about 2 minutes. To stop guessing over the internet, lockouts escalate: 5 wrong tries lock for 5 minutes, and **3 lockouts in a row lock the account until its PIN is cleared** (by a Manager, or by an Owner for a Manager or Owner); Managers and Owners see the lockouts.

**Khaidai Admin sign-in.** Email + password + TOTP (authenticator app). No SMS anywhere.

**Guest identity.** Each phone gets an anonymous, random 128-bit **device token** (httpOnly cookie, mirrored in localStorage) on first visit. It keys joining an Order after the Table Code, the Table Code guessing limit and spam limits (together with IP), "Plans this phone has opened", and Staff removing a phone from an Order. A Plan URL carries its own unguessable 128-bit id, so the URL is a shareable secret. No fingerprinting.

**Background jobs: Hangfire** with Postgres storage, in the worker: the 3-minute escalation as a delayed job per Round (cancelled on Accept), Idle Order flags, Plan deletion 30 days after the last change, hourly Popular recalculation, video and photo processing, and Table QR PDFs.

**Left open (hosting patch, leaning Azure):** cloud provider, region, object storage and CDN for media, edge WAF and rate limiting. The app enforces its own limits on device token and IP regardless.
