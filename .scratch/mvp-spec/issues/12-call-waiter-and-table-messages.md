# Call Waiter and Table messages

Type: grilling
Status: resolved
Blocked by: —
Map: [Khaidai MVP spec](../map.md)

## Question

How do a Guest's **Call Waiter** button and Staff **messages to a Table** work in the MVP? Already decided by the owner (2026-12-05): Guests get a **Call Waiter** button that calls Staff to the Table, and a Manager or other Staff can send an **in-app notification to one particular Table**. Both are in-app only: nothing reaches a phone whose page isn't open (no push notifications, no SMS).

Still to decide:
- **Call Waiter:** where the button sits in the Guest app (Menu · Order · Bill tabs), whether the Guest picks a reason (e.g. water, cutlery, help with the Menu) or it's just "come to my Table", how often it can be pressed (spam limits from QR abuse), what every phone at the Table sees ("Staff are coming", "Seen by <name>"), and how it differs from "Ask for the Bill".
- **On the Staff side:** which Roles and screens receive a call (Cashier view, Manager, Kitchen?), with what sound and repeat, how it is acknowledged and by whom, and whether an unanswered call escalates like an unaccepted Round.
- **Messages to a Table:** which Roles can send, whether they are preset messages, free text, or both (Bangla and English), what Guests see (a banner on every phone at the Table, kept in a list?), whether Guests can reply, and limits.
- Whether either needs new terms in `GLOSSARY.md`.

## Comments

- From the map's fog: in-app notices for Round accepted, ready and Voided are already settled by Guest journey; this ticket adds the Guest-to-Staff call and Staff-to-Table messages. Push notifications when the app isn't open were ruled out of scope on 2026-12-05.
- From Architecture and stack: live updates use SignalR groups per Order ("push a hint, reload the state"), and the Kitchen screen already has Start shift sound and a loud offline banner; a call to Staff can ride the same channel.

## Answer

Resolved by grilling on 2026-12-05. New terms **Waiter** (a Role), **Waiter Call** and **Table Message** are in `GLOSSARY.md`. Both features are in-app only: nothing reaches a phone whose page isn't open.

**New Role: Waiter** (five Roles now: Kitchen, Waiter, Cashier, Manager, Owner). A Waiter receives Waiter Calls and Bill requests, sees Table Codes, submits Rounds for Guests, and sends Table Messages. A Waiter can't record Payments, Void items, apply Discounts, or move Orders. Managers add and remove Waiters, as they do Kitchen and Cashier Staff.

**Waiter Call (the Guest's "Call Waiter" button).**
- A **bell button in the Guest app's header**, on the Menu, Order and Bill tabs. One tap sends it; **no reason to pick**.
- Every phone at the Table sees "Waiter called by <Guest>". The Guest who called can cancel it.
- **At most one open Waiter Call per Table.** Another tap from any phone just shows the call is already on its way. After it's answered, a phone can call again after **1 minute**. Only phones that entered the Table Code can call.
- On **Waiter, Cashier and Manager** screens (not Kitchen) the Table lights up with a bell and a **repeating sound until someone taps "Going"**, which records who answered. Guests then see "A waiter is coming", without the Staff member's name.
- Not answered in **3 minutes**: escalated to the Manager, using the same setting as Rounds that aren't Accepted.
- An open Waiter Call closes automatically when the Order closes.
- **"Ask for the Bill" stays separate**, with its own flow.

**Table Message.**
- **Any Role** (Kitchen, Waiter, Cashier, Manager, Owner) can send one to a single Table from that Table's card.
- Either a **fixed preset** in Bangla and English ("Your food will be a little late", "Please come to the counter", "The kitchen closes in 15 minutes", "We're sorry, an item you ordered is no longer available") or **free text** up to 160 characters.
- Every phone at the Table gets a **banner**, and the message stays in the **Order tab's timeline**, signed "from the Restaurant" (no Staff name).
- **Guests can't reply**; the Call Waiter button is their way to respond.
- Limit: **5 Table Messages per Table every 10 minutes**.
