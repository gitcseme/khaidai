# Staff workflow

Type: grilling
Status: resolved
Blocked by: —
Map: [Khaidai MVP spec](../map.md)

## Question

How do Staff work with Khaidai during service? How does a Round arrive (kitchen screen, sound, printer?), who accepts it and sets the ETA, how are Voids and "clear table" done, how is a Bill request handled and marked paid, and which Staff roles and permissions exist in the MVP?

## Answer

Resolved by grilling. New terms (Role, Accept, ETA, Ready, Sold Out, Discount, Payment, Clear Table, Idle Order) are in `GLOSSARY.md`.

**Devices.** One Staff web app that runs in any browser: a kitchen view for a wall-mounted tablet or old phone, and a counter view for the Cashier's phone or PC. No printer in the MVP.

**Roles and identity.** Three Roles, and one Staff member can hold several:
- **Kitchen**: sees, Accepts and Voids Rounds, sets and changes the ETA, marks Ready, marks a Menu Item Sold Out.
- **Cashier**: handles Bill requests, records Payments, Voids items, moves an Order to another Table, submits Rounds for Guests.
- **Manager**: everything above, plus Discounts, Clear Table, reopening a paid Bill, editing the Menu, managing Staff, and Restaurant settings.

Each Staff member has a personal account (phone number + PIN). A shared device stays signed in, and the PIN is asked again before a sensitive action (Void, Discount, Clear Table, reopening a Bill), so every one is recorded against a named person.

**A Round arriving.** It appears live in the kitchen view with a sound that repeats until someone Accepts it. If no one Accepts it within 3 minutes (the Restaurant can change this), the Manager's view raises it too. There is one kitchen queue; Rounds are never split by station, so a Round stays prepared and timed as a unit. If a Staff device loses its connection, it shows a loud, full-width offline banner. The 3-minute escalation is the fallback, and Guests' Rounds stay at "Waiting for kitchen".

**Accept, ETA, Ready.** Kitchen Accepts the whole Round with one tap and picks an ETA from preset buttons (10 / 15 / 20 / 30 / 45 min). There are no per-Menu-Item prep times. The ETA can be changed later, and Guests see the change. Kitchen marks the Round Ready. **Ready is the last status: Served is dropped** (there is no waiter Role to tap it, and Guests can see their food arrive). Accept, ETA changes and Ready can be undone for about 10 seconds; after that only a Manager can change them.

**Sold Out.** Kitchen marks a Menu Item Sold Out and can switch it back by hand. Otherwise it resets automatically at the Restaurant's business-day cut-off (default 04:00, can be changed).

**Voids and changes.** Kitchen, Cashier and Manager can Void any item before the Bill is paid, and must pick a reason: sold out, Guest changed mind, wrong item, mistaken/prank Round, or other. Before Accepting, Kitchen can Void a whole Round, which is how a prank Round is rejected. A submitted Round is never edited: a change is a Void plus a new Round, so the record only ever grows.

**Rounds by Staff.** Staff can submit a Round to a Table from the Staff app, for Guests without a phone or data. Every phone at the Table shows it labelled "by Staff".

**Moving an Order.** Cashier or Manager can move an open Order to a **free** Table, and the Guests' phones follow it. Merging Orders from two Tables and splitting one Order are out of scope.

**Bill request → paid.**
1. Anyone at the Table taps "Ask for the Bill", and the Table lights up in the Cashier view.
2. Guests can still submit Rounds until the Bill is paid.
3. Manager can apply a Discount to the whole Bill, as a percentage or fixed amount, with a reason.
4. Cashier records one or more Payments (cash or card, each with an amount). The Bill is paid when they add up to the total. An optional field records the official VAT challan number.
5. When the Bill is paid, the Order closes, the Table is freed, and the **gapless serial Bill number is assigned**.

Splitting the Bill per Guest is out of scope. A Manager can reopen a paid Bill, with a reason, and it keeps the same number. After payment, Guests' phones show the final Bill read-only ("Paid, thank you") until the Guest leaves the page. The next scan of that Table's QR code starts a fresh Order.

**Clear Table and Idle Orders.** Clear Table closes an Order **without payment** (walk-out, test Order). It is Manager only, needs a reason, and assigns no Bill number. An Order with no new Round for 3 hours (the Restaurant can change this) is flagged as an Idle Order. The flag is only an alert; it never closes the Order.

## Comments

- Amended by QR abuse: every Staff Role sees the current **Table Code** for each Table and tells it to seated Guests. The code changes when the Order closes. A Manager can generate a new one mid-visit. Cashier or Manager can **remove a phone** from an Order (PIN and reason required).
- Amended by Restaurant onboarding: there is a fourth Role, **Owner** (all Manager powers, plus sales history and reports). Managers see only today's sales. Only an Owner manages Managers and Owners. Staff choose their own 4-digit PIN at first sign-in. A forgotten PIN is cleared by a Manager (or by an Owner, for a Manager), and no one else ever sees a PIN.

- Amended by Architecture and stack: the Staff app is an installable PWA; Kitchen mode starts with a **Start shift** tap (unlocks sound, keeps the screen awake) and shows a loud banner when offline or sound is blocked. Staff can sign in from any device; 3 PIN lockouts in a row lock the account until cleared, and Managers and Owners see the lockouts.
- Amended by Call Waiter and Table messages: a fifth Role, **Waiter** (Waiter Calls and Bill requests, Table Codes, submitting Rounds for Guests, Table Messages; no Payments, Voids, Discounts or moving Orders). **Waiter Calls** light up the Table with a repeating sound on Waiter, Cashier and Manager screens until someone taps "Going", and escalate to the Manager after 3 minutes. Any Role can send a **Table Message** (preset or free text) from a Table's card.
