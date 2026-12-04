# QR abuse

Type: grilling
Status: resolved
Blocked by: 02
Map: [Khaidai MVP spec](../map.md)

## Question

How do we stop someone ordering to a Table they aren't sitting at, for example from home with a photo of a Table QR code, or a prank Round to a neighbouring Table? Weigh options such as Staff confirming the first Round, a short-lived Table code, rotating QR codes, or limits on idle Orders, against friction for real Guests.

## Comments

- From Staff workflow: before Accepting, Kitchen can Void a whole Round with the reason "mistaken/prank Round". Every new Round already needs a Kitchen tap to Accept it. An Order with no new Round for 3 hours is flagged as an Idle Order (alert only). Staff have personal accounts, so prank-handling actions are recorded against a named person. Weigh any extra anti-abuse step against this existing gate.

## Answer

Resolved by grilling. The mechanism was proposed by the owner. New terms (Table Code, Plan Code) are in `GLOSSARY.md`.

**What we protect against.** Ordering from home with a photo of the QR code, and spam. A prank by a neighbouring Table is handled by Rounds being labelled with who sent them, plus Kitchen's Void. Anyone with access seeing a Table's live Carts and display names is accepted, because names are chosen by Guests and Orders hold no payment details. Rejected options: location checks (GPS indoors is unreliable, and asking for permission adds friction), Wi-Fi checks (no restaurant Wi-Fi assumed), rotating QR codes (need a screen at each Table), and a printed Table code (can be photographed too). My earlier proposal, "Staff confirm a new Table", was replaced by the Table Code.

**Table Code.**
- Every Table has a **4-digit Table Code**, **always on**: there is no setting to switch it off, because without it abuse can't be prevented.
- Every phone that scans a Table's QR code must enter the current code before it can join the Order or send a Round. That includes choosing a Plan, which comes after the code.
- **Restaurant Staff give the code to the Guests.** Every Staff Role (Kitchen, Cashier, Manager) can see the current code for every Table.
- The code **changes whenever the Table's Order closes** (Bill paid, or Clear Table), so the next Guests get a new one. A Manager can also generate a new code mid-visit if it leaks.
- Guessing limit: 5 wrong tries per phone, then 5 minutes' wait.
- A phone that has entered the code stays joined until the Order closes, so it doesn't need the code again after a refresh or a dropped connection.
- The Kitchen Accept gate stays in place as well.

**Plan Code.**
- Every Plan gets a **6-character Plan Code** (e.g. `K7M2QX`), without look-alike characters such as 0/O and 1/I. It works **only at the Plan's own Restaurant**.
- The Plan URL still exists for sharing over Messenger and WhatsApp, and carries the code inside it.
- At the Table, after the Table Code, "Choose Plan" offers the Plans this phone remembers, a box to **type the Plan Code**, or the link. The person who makes the Plan gets the code to remember.
- Guessing is limited in the same way. The worst a guess reveals is a stranger's food picks.
- A Plan allows at most 20 people.

This settles the "abuse of Plan URLs" question from the map's fog.

**Limits against spam** (fixed by Khaidai, not set by each Restaurant): at most 1 Round per phone every 30 s, 30 lines per Round, a quantity of 20 per line, and 15 phones per Order. Guests who hit a limit see a friendly message.

**Removing a phone.** Cashier or Manager can remove a phone from an Order (PIN and reason required). That phone can't rejoin the Order. Rounds it already sent are handled by the normal Void.

**Phones after the visit.** A phone's link to an Order ends when the Order closes. Sending again needs a new scan and the new Table Code.
- Amended by Call Waiter and Table messages: more limits. At most one open Waiter Call per Table, and a phone can call again only 1 minute after the last call was answered. Staff can send at most 5 Table Messages per Table every 10 minutes.
