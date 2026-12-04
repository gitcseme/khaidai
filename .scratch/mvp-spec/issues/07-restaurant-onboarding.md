# Restaurant onboarding

Type: grilling
Status: resolved
Blocked by: 03
Map: [Khaidai MVP spec](../map.md)

## Question

How does a new Restaurant get onto Khaidai in the MVP? Self-serve signup or set up by the Khaidai team; who enters the Menu and photos; how Tables are created and QR codes generated and printed; how Staff accounts are invited; and what a tenant admin can change afterwards.

## Comments

- From Guest journey: **the Restaurant uploads its own Menu Item videos** (in the MVP), as well as photos. Onboarding needs an upload flow that works from a phone, plus guidance on filming.
- From adding the Plan: onboarding must capture what the **Restaurant finder** needs: the Restaurant's area (a fixed list or free text?), its address, and a listing switch (listed by default once the Menu is published). It must also give the Restaurant its own **public Menu link** to share. Decide what the Restaurant's page shows besides the Menu (photos, opening hours, phone number?).
- From Menu Item content model: **Khaidai Admin** (the Khaidai team) is a separate actor from a Restaurant's Manager. For each Restaurant they set the maximum photos per Menu Item (default 3) and whether video is allowed (default off). Decide who does what during onboarding: does Khaidai Admin create the Restaurant, or the Restaurant sign itself up? Menu entry must cover Option Groups, Serving Hours per Category, Hidden items, the default language, and the "prices include VAT" setting.
- From Popularity signals: Managers pick up to 5 **Recommended** Menu Items in Menu editing.
- Amended by Architecture and stack: Staff sign in with phone number + PIN **from any device** (no pairing), so lockouts escalate: **3 lockouts in a row lock the account until its PIN is cleared** (by a Manager, or an Owner for a Manager or Owner), and Managers and Owners see the lockouts. Video is now **15 s max**.
- Amended by Owner reports: "sales history and reports" is, for the MVP, just a **list of Orders by date** (Today, Yesterday, or a date range) with tap-through to each Bill, and a count and sum on top. The Manager sees the same list for Today only.
- Amended by Call Waiter and Table messages: there is a fifth Role, **Waiter**, which Managers add and remove like Kitchen and Cashier Staff.

## Answer

Resolved by grilling. New and changed terms (Owner as a Role, Go live, Area; Khaidai Admin widened) are in `GLOSSARY.md`.

**Creating a Restaurant.** No self-serve signup in the MVP. **Khaidai Admin** creates the Restaurant in the back office, with its public Menu link slug, and its **first Owner**. Khaidai Admin may also enter or edit the Menu on the Restaurant's behalf, using the same editor as the Restaurant, with every change recorded against the person who made it. There is no spreadsheet import.

**Go live.** A Restaurant has one **Go live** switch, not Menu versions. Before going live, its Table QR codes and public Menu link show "Opening soon" and it is not in the finder. After going live, every Menu edit shows to Guests at once (Hidden covers draft items). An Owner or Manager flips the switch on. Khaidai Admin can take a Restaurant back offline, which is how a Restaurant is suspended.

**Roles: Owner added.** There are four Roles: Kitchen, Cashier, Manager and **Owner**.
- **Owner:** everything a Manager can do, plus sales history and reports (contents decided in Owner reports).
- **Manager:** sees only today's sales summary, enough to close the cash drawer.
- **Who manages whom:** only an Owner adds or removes Managers and Owners, and clears a Manager's PIN. Managers add and remove Kitchen and Cashier Staff and clear their PINs. The last active Owner can't be removed.

**Staff accounts.**
1. The Manager (or Owner) adds a Staff member with a name, a phone number and Roles. No SMS is sent.
2. On first sign-in with that phone number, the Staff member chooses their own **4-digit PIN**. No one else ever sees it.
3. An account without a PIN can only be claimed for **24 hours** after it is added or its PIN is cleared. After that it needs clearing again.
4. If a Staff member forgets their PIN, the Manager **clears it**, and the Staff member sets a new one at their next sign-in.
5. After 5 wrong PIN tries, the account locks for 5 minutes.
6. Deactivating a Staff member keeps their history.

**Tables and QR codes.** The Manager adds Tables by label (e.g. "1", "Roof 3"). Each Table's QR code is **permanent** (the Table Code is what changes), so the cards never need reprinting. The Staff app makes a print-ready PDF with one card per Table: the Restaurant name, the Table label, the QR code, and "Ask Staff for your Table Code" in Bangla and English. The Restaurant prints the cards itself. A deleted Table's QR code shows "This table no longer exists".

**Restaurant profile (finder and Restaurant page).**
- **Area:** chosen from a fixed list Khaidai Admin maintains (city › area, e.g. Dhaka › Dhanmondi).
- **Address:** free text.
- **Restaurant page:** the name in Bangla and English, a logo, one cover photo, a phone number (tap to call), and opening hours as text to read only. The opening hours don't control ordering; Serving Hours do.
- **Listed in finder:** on by default once the Restaurant goes live. The Manager can switch it off.

**Public Menu link.** `khaidai.app/r/<slug>`, e.g. `/r/star-kabab-dhanmondi`. Khaidai Admin sets the slug and is the only one who can change it, because changing it breaks posters already printed.

**Settings split.**
- **Manager:** profile, Tables, Staff, Menu, Recommended items, default language, VAT rate and "prices include VAT", service charge, business-day cut-off, the escalation time, and the idle limit.
- **Owner:** all of the Manager's settings, plus managing Managers and Owners.
- **Khaidai Admin only:** media limits, the slug, going offline or suspending, and the Area list.

**Media upload.** Photos and video are uploaded from the phone's camera or gallery in the Staff app's Menu editor. Photos are cropped to a fixed shape and compressed on the phone before upload. Video can be trimmed to 15 s (lowered from 30 s by Architecture and stack). A short in-app tips screen covers filming (good light, a steady hand, 10–15 s, the dish close up).
