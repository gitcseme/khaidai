# Architecture and stack

Type: grilling
Status: open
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
