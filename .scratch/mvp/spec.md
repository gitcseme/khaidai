# Khaidai MVP

Status: ready-for-agent

Decision record: [Khaidai MVP spec map](../mvp-spec/map.md) and its resolved tickets. Vocabulary: `GLOSSARY.md`. Architecture: `docs/adr/`.

## Problem Statement

In a dine-in Restaurant in Bangladesh, Guests wait for a waiter to bring a paper Menu, wave to get attention, call out their order, and wait again for the Bill. The Menu is usually a laminated card without photos, so Guests guess what a dish is, and a group spends much of the visit deciding what to eat. Orders taken by voice get misheard, the kitchen gets them late or on scraps of paper, and nobody at the Table knows when the food is coming. At the end, the Bill is worked out by hand, VAT and service charge are opaque, and the Owner has no record of the day except a cash drawer and a notebook.

Restaurants can't fix this with existing tools: POS systems are built for the counter, not for the Table, and ordering apps are built for delivery. Guests use budget Android phones on patchy mobile data, won't install an app or create an account to eat lunch, and read Bangla or English.

## Solution

Khaidai is a multi-tenant web service where each Restaurant is a tenant.

**At the Table.** A Guest scans the Table's QR code with their phone camera, enters the 4-digit Table Code a member of Staff tells them, and joins the Table's Order. No app and no sign-in. They browse a rich Menu in Bangla or English, with photos, a short video, Options, tags, Popular and Recommended badges. Each phone has its own Cart, and every Cart at the Table is visible live to everyone, so friends can see what the others are picking and copy it ("me too"). Each Guest sends their own Round to the kitchen. Every phone sees every Round's status and ETA, any Voids, and the running Bill. A Guest can call a waiter with one tap or ask for the Bill. The Bill shows subtotal, service charge, VAT and a rounding line, and is paid at the counter in cash or by card.

**Before the visit.** A group can find a Restaurant by name and area, or open its public Menu link from Facebook, Google Maps or a poster, and browse the same Menu from home. Someone starts a Plan, shares its link or Plan Code on WhatsApp or Messenger, and everyone adds their picks live. At the Table, after the Table Code, one person chooses the Plan; the whole Plan lands in their Cart with each line marked with who picked it, at today's prices, with anything unavailable shown disabled, and they send it as one Round.

**For the Restaurant.** Staff use one web app on tablets, phones and PCs, with five Roles: Kitchen, Waiter, Cashier, Manager and Owner. The Kitchen gets Rounds live with a repeating sound, Accepts them with an ETA, and marks them Ready. Waiters answer Waiter Calls. Cashiers record Payments against the Bill, which gets a gapless serial number when paid. Managers edit the Menu, manage Staff and Tables, apply Discounts, Clear Tables and set the Restaurant up. The Owner sees the list of Orders for any day. Khaidai Admin creates each Restaurant and its first Owner, can enter the Menu on its behalf, and sets media limits.

## User Stories

### Arriving at the Table

1. As a Guest, I want to scan the QR code on my Table with my phone's normal camera, so that I can see the Menu without installing anything.
2. As a Guest whose camera can't scan, I want a short URL printed under the QR code, so that I can type it instead.
3. As a Guest, I want to be asked for my Table's 4-digit Table Code after scanning, so that only people sitting at the Table can order to it.
4. As a Guest, I want the Table Code screen to tell me to ask Staff for the code, so that I know where to get it.
5. As a Guest, I want to be told how many tries I have left after a wrong Table Code, so that I don't lock myself out by accident.
6. As a Guest who entered 5 wrong codes, I want to be told to wait 5 minutes or ask Staff, so that I understand why I can't continue.
7. As a Guest, I want to stay joined to my Table's Order after a refresh or a dropped connection without entering the code again, so that a flaky network doesn't interrupt my meal.
8. As a Guest, I want to choose a display name when I join, so that the others at my Table know which picks are mine.
9. As a Guest at a Restaurant that hasn't gone live, I want the QR code to show "Opening soon", so that I know it isn't broken.
10. As a Guest who scans the QR code of a deleted Table, I want to see "This table no longer exists", so that I ask Staff for help.
11. As a Guest arriving at a Table whose previous Order has closed, I want to start fresh with the new Table Code, so that I never see the last group's Order.

### Browsing the Menu

12. As a Guest, I want the Menu in my Restaurant's default language with a Bangla/English toggle in the header, so that I can read it comfortably.
13. As a Guest, I want to see the other language when something has no text in the one I chose, so that I never see a blank.
14. As a Guest, I want sticky Category chips, with "Popular" first, so that I can jump around a long Menu.
15. As a Guest, I want each Menu row to show a thumbnail, name, short description, serves-N, tags, price and "+ Add", so that I can choose without opening every item.
16. As a Guest, I want a placeholder with the item's initials on the Category colour when there is no photo, so that the Menu still looks tidy.
17. As a Guest, I want to filter the Menu by Vegetarian and "No beef", so that I only see what I can eat.
18. As a Guest, I want to see spice level, Vegetarian, Contains beef, Contains seafood and Contains nuts tags, so that I can avoid what I don't want.
19. As a Guest, I want Popular and Recommended badges on Menu rows and detail pages, so that I can find the dishes others like and the chef's picks.
20. As a Guest, I want Sold Out items shown greyed with "Sold out today", so that I don't try to order them.
21. As a Guest, I want items outside their Category's Serving Hours shown greyed with "available from 7:00", so that I know when I can order them.
22. As a Guest, I want to tap a Menu row to open the Menu Item's detail page, so that I can see everything about the dish.
23. As a Guest, I want a swipeable gallery on the detail page, with the video first when there is one, so that I can see what I'm ordering.
24. As a Guest on mobile data, I want videos never to autoplay or preload, and to see their length and approximate size before I tap, so that I control my data use.
25. As a Guest, I want a video to start muted when I tap it, so that I don't disturb the room.
26. As a Guest, I want the detail page to show the name in my language with the other language underneath, price, serves-N, tags, description and ingredients, so that I understand the dish.
27. As a Guest, I want the detail page to say "Your Table has already ordered N× of this", so that we don't order the same thing twice by mistake.
28. As a Guest, I want to pick Options such as Portion, Spice or Extras, with the price and serves-N updating as I pick, so that I know what I'll get and pay.
29. As a Guest, I want required Option Groups to stop me adding until I choose, and pick-several groups to respect their maximum, so that the kitchen gets a complete order.
30. As a Guest, I want to add a note of up to 100 characters to a line, such as "less oil", so that the kitchen knows my preference.
31. As a Guest, I want to see a set menu's contents in its description, so that I know what's included.
32. As a Guest on a slow connection, I want the first screen to load quickly and the Menu to be cached on my phone, so that the app stays usable when the network drops.

### Cart and sending a Round

33. As a Guest, I want "+ Add" to turn into a quantity control, so that I can change how many I want in place.
34. As a Guest, I want a Cart bar showing my item count and total, opening a Cart sheet, so that I can review before sending.
35. As a Guest, I want my Cart kept on my phone, so that it survives a refresh or a dropped connection.
36. As a Guest, I want to see the others' picks live, as a passing "Asha just picked Kacchi Biryani" strip, "Asha picked this" on Menu rows, and a "Picking now" section on the Order tab, so that we can decide together.
37. As a Guest reviewing my Cart, I want the others' Carts folded into one line each that I can open, so that my own Cart stays clear.
38. As a Guest, I want "me too" on another Guest's unsent picks, so that I can copy a dish with its Options into my Cart in one tap.
39. As a Guest, I want only myself to be able to change or send my Cart, so that nobody else changes my order.
40. As a Guest, I want to "Send Round to kitchen" from my Cart and land on the Order tab, so that I can follow it.
41. As a Guest, I want my Round to show Sending, then Waiting for kitchen, so that I know it arrived.
42. As a Guest on a dropped connection, I want a Round that didn't arrive to show "Not sent" with Retry, and a retry never to create a duplicate, so that the kitchen gets my order exactly once.
43. As a Guest who hits a limit (1 Round per phone every 5 s, 30 lines per Round, a quantity of 20 per line), I want a friendly message, so that I know what to do.
44. As a Guest, I want to send more Rounds at any time until the Bill is paid, so that we can order dessert later.

### Following the Order

45. As a Guest, I want the Order tab to show every Round at the Table, who sent it ("by Staff" for Staff Rounds), its items, and its status, so that the whole Table knows what's coming.
46. As a Guest, I want to be told when a Round is Accepted, with an ETA countdown ("Cooking · ~15 min"), so that I know how long to wait.
47. As a Guest, I want to see the ETA change if the Kitchen changes it, so that I'm never misled.
48. As a Guest, I want to be told when a Round is Ready, so that I know it's on its way.
49. As a Guest, I want a Voided item to stay on the list crossed out as "removed by Staff", with a notice on every phone, so that nobody is surprised by the Bill.
50. As a Guest, I want "+ Me too" on every line of a sent Round and "Copy <Guest>'s picks to my Cart" for the whole Round, including my own earlier Rounds, so that we can reorder easily.
51. As a Guest copying a Round, I want Voided and Sold Out items skipped and to land back on the Menu with the items in my Cart, so that I can change them before sending.
52. As a Guest, I want copying from a Round to be possible only after the kitchen has received it and before the Bill is paid, so that I never copy something that wasn't really ordered.

### Waiter Calls and Table Messages

53. As a Guest, I want a "Call Waiter" bell in the header on every tab, so that I can get Staff's attention without waving.
54. As a Guest, I want one tap to call, with no reason to pick, so that it's effortless.
55. As a Guest, I want every phone at my Table to see "Waiter called by Asha" and then "A waiter is coming" once someone answers, so that we don't all call.
56. As a Guest who called, I want to cancel the call, so that I can undo a mistake.
57. As a Guest, I want a second tap while a call is open to just show it's on its way, and to be able to call again 1 minute after it's answered, so that calls aren't duplicated.
58. As a Guest, I want messages from the Restaurant to appear as a banner on my phone and stay in the Order tab's timeline, signed "from the Restaurant", so that I don't miss news like a delay.

### The Bill

59. As a Guest, I want a Bill tab showing the items, subtotal, any Discount, service charge, VAT, a rounding line and the total, so that I understand what I'm paying.
60. As a Guest, I want "Ask for the Bill" so that Staff come to settle up, with every phone showing "Staff are coming".
61. As a Guest, I want to keep ordering after asking for the Bill until it's paid, so that a late coffee is still possible.
62. As a Guest, I want my phone to show the final Bill read-only ("Paid, thank you") after payment, so that I have a record until I leave the page.
63. As a Guest, I want my phone's link to the Order to end when the Order closes, so that I can't order to a Table I've left.

### Finding a Restaurant and the public Menu

64. As a Guest at home, I want to search Restaurants by name in Bangla or English, so that I can find the one my friends mentioned.
65. As a Guest at home, I want area chips from a fixed Area list ("All areas" first), so that I can see what's near where we're going.
66. As a Guest, I want each finder result to show the logo, both names, the area and its top Popular dish, so that I can choose.
67. As a Guest, I want a Restaurant page with a cover photo, logo, names in Bangla and English, area and address, opening hours to read, and a tap-to-call phone number, above the same Menu Guests see at the Table, so that I know what to expect.
68. As a Guest, I want to open a Restaurant's public link (`khaidai.app/r/<slug>`) from Facebook, Google Maps or a poster and land on its page, so that I can browse its Menu from anywhere.
69. As a Restaurant, I want my public page to be real HTML that search engines index and link previews show, so that people find us.
70. As a Guest browsing from a distance, I want a clear "Planning from a distance · nothing is sent to the kitchen" strip and "+ Plan" instead of "+ Add", so that I never think I'm ordering.
71. As a Guest browsing from a distance, I want Categories outside their Serving Hours greyed but still addable to a Plan, so that we can plan breakfast the night before.
72. As a Restaurant that hasn't gone live or has switched off its finder listing, I want to stay out of the finder, so that Guests only find me when I'm ready.

### Making a Plan

73. As a Guest, I want the first "+ Plan" on a dish to open "Start a Plan" with a prefilled Plan name and my display name, so that starting takes one step.
74. As a Guest who started a Plan, I want the share sheet to open straight away with the Plan URL, the Plan Code shown large, and WhatsApp, Messenger and Copy link buttons, so that I can invite my friends at once.
75. As a Guest, I want to see that anyone with the link can add picks until a given date, so that I know how long it lasts.
76. As a Guest in a Plan, I want bottom tabs Menu · Plan, with a "Plan · N items · M people" bar on the Menu, so that I can switch between browsing and the group's picks.
77. As a Guest in a Plan, I want the Plan tab to show the Plan name, Restaurant, people, Plan Code and "Available until <date> · changes save themselves", so that I know its state.
78. As a Guest in a Plan, I want one section per person, mine first, with each line's price and my lines' quantity controls, so that I can see and change my picks.
79. As a Guest in a Plan, I want "+ Me too" on each of another person's lines and "Copy all to mine" per person, so that I can copy their picks.
80. As a Guest in a Plan, I want each person's section to show the plain total of their own picks, without VAT or service charge, so that I know roughly what I picked.
81. As a Guest in a Plan, I want one Estimated Bill for the whole Plan below everyone's picks (subtotal, service charge, VAT, rounding, estimated total), marked as today's prices, so that the group knows roughly what the visit costs.
82. As a Guest in a Plan, I want to see others' picks live and Menu rows saying "Asha picked this", so that we plan together.
83. As a Guest who opens a Plan URL, I want a "Join <Plan name>" sheet that says who is already picking and asks for my display name, then lands me on the Plan tab, so that joining is instant.
84. As a Guest, I want a Plan to be deleted 30 days after its last change, with the date shown, so that old Plans don't pile up.
85. As a Guest, I want a Plan to hold at most 20 people, so that a leaked link can't be flooded.

### Choosing a Plan at the Table

86. As a Guest at the Table, I want "Choose Plan" to pop up right after the Table Code when my phone has opened a Plan for this Restaurant, so that I don't have to look for it.
87. As a Guest at the Table, I want the Choose Plan sheet to list the Plans my phone has opened for this Restaurant (name, items, people), so that I can pick one.
88. As a Guest at the Table, I want one box that takes a Plan Code or a Plan link from a friend, so that I can use a Plan made on someone else's phone.
89. As a Guest at the Table, I want "Not now, I'll pick here", and a "Choose Plan" button that stays on the Menu, so that I can choose later or again.
90. As a Guest, I want a code for another Restaurant's Plan to say "That Plan is for <Restaurant>. It can only be chosen there.", so that I understand.
91. As a Guest who chose a Plan, I want the whole Plan in my Cart with each line marked "picked by <name>", at today's prices, so that I can review and send it as one Round.
92. As a Guest who chose a Plan, I want a "what changed" summary listing price changes and every item that can't be ordered now, so that nothing is a surprise.
93. As a Guest, I want Sold Out items and items outside their Serving Hours to land in my Cart as greyed, disabled lines with their reason, never sent and not counted in the total, so that I see what didn't make it.
94. As a Guest, I want to remove a disabled line, and to see it become active again if the item becomes available before I send, so that I stay in control.
95. As a Guest, I want items the Restaurant removed from the Menu listed only in the summary, so that I know they're gone.
96. As a Guest, I want a Plan to stay usable after it's chosen, so that it can be chosen again.

### Kitchen

97. As Kitchen, I want a full-screen Kitchen mode with a "Start shift" tap that turns on sound and keeps the screen awake, so that the tablet on the wall never misses a Round.
98. As Kitchen, I want a loud banner when the device is offline or sound is blocked, so that I know to fix it.
99. As Kitchen, I want new Rounds to appear live in one queue with a sound that repeats until someone Accepts, so that nothing waits unnoticed.
100. As Kitchen, I want to see each line's Options and note, and who sent the Round, so that I cook it right.
101. As Kitchen, I want to Accept a whole Round with one tap and pick an ETA from 10 / 15 / 20 / 30 / 45 min, so that Guests know when to expect it.
102. As Kitchen, I want to change the ETA later, so that Guests are kept informed.
103. As Kitchen, I want to mark a Round Ready, so that Guests know it's coming.
104. As Kitchen, I want to undo Accept, an ETA change or Ready for about 10 seconds, so that a mis-tap is harmless.
105. As Kitchen, I want to Void a whole Round before Accepting, so that I can reject a prank.
106. As Kitchen, I want to Void any item before the Bill is paid, with a reason (sold out, Guest changed mind, wrong item, mistaken/prank Round, other), so that the Bill stays right.
107. As Kitchen, I want to mark a Menu Item Sold Out and back, and have Sold Out reset automatically at the business-day cut-off, so that tomorrow starts clean.
108. As Kitchen, I want to see each Table's current Table Code, so that I can tell Guests if asked.
109. As Kitchen, I want to send a Table Message to one Table, so that I can tell them about a delay.

### Waiter

110. As a Waiter, I want Waiter Calls to light up the Table with a bell and a repeating sound until someone taps "Going", so that every call is answered.
111. As a Waiter, I want my "Going" recorded against my name, so that the team knows who took it.
112. As a Waiter, I want Bill requests to light up the Table, so that I can go to it.
113. As a Waiter, I want to see each Table's current Table Code, so that I can tell seated Guests.
114. As a Waiter, I want to submit a Round for Guests without a phone or data, shown as "by Staff", so that everyone can order.
115. As a Waiter, I want to send a preset or free-text Table Message to one Table, so that I can reach Guests without walking over.
116. As a Waiter, I want not to be able to take Payments, Void, Discount or move Orders, so that my Role stays simple and safe.

### Cashier

117. As a Cashier, I want Bill requests and Waiter Calls to light up the Table, so that I settle up quickly.
118. As a Cashier, I want to record one or more Payments (cash or card, each with an amount) until they add up to the total, so that mixed payments work.
119. As a Cashier, I want an optional field for the official VAT challan number, so that the Bill can be matched to the fiscal receipt.
120. As a Cashier, I want optional buyer name and BIN fields, required above Tk 25,000, so that the Bill meets the rules for large Bills.
121. As a Cashier, I want the Bill to get its gapless serial number when paid, and the Order to close and the Table to be freed, so that the next Guests start fresh.
122. As a Cashier, I want to move an open Order to a free Table, with the Guests' phones following it, so that a group can change seats.
123. As a Cashier, I want to Void items with a reason, so that mistakes come off the Bill.
124. As a Cashier, I want to remove a phone from an Order (PIN and reason), so that a stranger can't keep ordering to the Table.
125. As a Cashier, I want to submit Rounds for Guests, so that Guests without a phone can order.

### Manager

126. As a Manager, I want everything a Cashier and Kitchen can do, so that I can cover any post.
127. As a Manager, I want to apply a Discount to the whole Bill, as a percentage or fixed amount, with a reason, so that I can make things right.
128. As a Manager, I want to Clear Table (close an Order without payment, with a reason, and no Bill number), so that walk-outs and test Orders don't stay open.
129. As a Manager, I want to reopen a paid Bill with a reason, keeping its number, so that I can correct a mistake.
130. As a Manager, I want a Round not Accepted within the escalation time (default 3 minutes) and a Waiter Call not answered within it raised on my screen, so that nothing is forgotten.
131. As a Manager, I want Idle Orders (no new Round for 3 hours by default) flagged but never closed automatically, so that I can check on them.
132. As a Manager, I want to generate a new Table Code mid-visit if it leaks, so that I can stop strangers ordering.
133. As a Manager, I want to see today's Orders, so that I can follow the day.
134. As a Manager, I want to edit the Menu: Categories and Menu Items with Bangla and English text, prices, Option Groups, tags, serves-N, Hidden, and Serving Hours per Category, ordered by dragging, so that it matches my kitchen.
135. As a Manager, I want to upload photos and a video per Menu Item from my phone's camera or gallery, cropped and compressed on the phone, video trimmed to 15 s, with a filming tips screen, so that the Menu looks good without a photographer.
136. As a Manager, I want to change a video's poster frame, so that the best moment shows.
137. As a Manager, I want to pick up to 5 Recommended Menu Items, so that I can push the chef's specials.
138. As a Manager, I want Menu edits to show to Guests at once after Go live, with Hidden for drafts, so that I can keep the Menu current.
139. As a Manager, I want price changes never to change a Round already sent, so that Bills stay fair.
140. As a Manager, I want to add Tables by label and print a PDF of permanent QR cards (Restaurant name, Table label, QR code, short URL, "Ask Staff for your Table Code" in Bangla and English), so that I set up Tables once.
141. As a Manager, I want to delete a Table, so that its QR code stops working.
142. As a Manager, I want to add Kitchen, Waiter and Cashier Staff with a name, phone number and Roles, clear their PINs, and deactivate them while keeping their history, so that I run my team.
143. As a Manager, I want to see when an account is locked out after wrong PINs, so that I can spot someone guessing.
144. As a Manager, I want to set the profile, default language, VAT rate and "prices include VAT", service charge, business-day cut-off, escalation time, idle limit, and whether we're listed in the finder, so that Khaidai fits my Restaurant.
145. As a Manager or Owner, I want to flip Go live when the Menu is ready, so that the QR codes and public link open.

### Staff accounts and sign-in

146. As Staff, I want to sign in with my phone number and 4-digit PIN from any device, so that I can use whatever device is at hand.
147. As new Staff, I want to choose my own PIN at first sign-in within 24 hours of being added, so that nobody else ever knows it.
148. As Staff, I want a shared device to stay signed in, and my PIN asked again before a sensitive action (Void, Discount, Clear Table, reopening a Bill, removing a phone), so that every sensitive action is recorded against me.
149. As Staff, I want 5 wrong PINs to lock my account for 5 minutes, and 3 lockouts in a row to lock it until my PIN is cleared, so that nobody can guess my PIN.
150. As Staff who forgot my PIN, I want my Manager (or the Owner, for a Manager or Owner) to clear it so that I set a new one, so that I'm never stuck.

### Owner

151. As an Owner, I want everything a Manager can do, so that I can run the Restaurant.
152. As an Owner, I want to add and remove Managers and Owners and clear their PINs, with the last active Owner protected from removal, so that the Restaurant always has an Owner.
153. As an Owner, I want a list of Orders for Today, Yesterday or any date range, one row per Order with time completed, Table, Bill number, total and how it was paid, so that I know what was sold.
154. As an Owner, I want the number of Orders and the sum of their totals at the top of the list, so that I see the day at a glance.
155. As an Owner, I want to tap an Order to see its Bill with its items, so that I can check any visit.
156. As an Owner, I want Today to include Orders in progress with their running total, and Cleared Tables marked "Cleared, not paid" and left out of the sum, so that the list tells the truth.

### Khaidai Admin

157. As Khaidai Admin, I want to sign in with email, password and an authenticator app, so that cross-tenant access is well protected.
158. As Khaidai Admin, I want to create a Restaurant with its slug and its first Owner, so that it can start setting up.
159. As Khaidai Admin, I want to enter or edit a Restaurant's Menu on its behalf, with every change recorded against me, so that I can onboard Restaurants that need help.
160. As Khaidai Admin, I want to set each Restaurant's maximum photos per Menu Item (default 3, up to 10) and whether video is allowed (default off), with lowering a limit keeping existing media, so that storage stays under control.
161. As Khaidai Admin, I want to change a Restaurant's slug, so that only we can break printed posters, deliberately.
162. As Khaidai Admin, I want to take a Restaurant offline (suspend it) and back, so that I can stop a Restaurant from taking orders.
163. As Khaidai Admin, I want to maintain the Area list (city › area), so that the finder's filter stays clean.

### Across the system

164. As a Restaurant, I want my data never visible to another Restaurant, so that tenants are isolated.
165. As a Restaurant, I want Popular worked out automatically from the last 7 days of paid Orders, so that the badge stays honest.
166. As a Guest, I want everything to work on a 360 px Android phone in Chrome, Opera or UC Browser, so that my budget phone is enough.

## Implementation Decisions

### Architecture (ADRs 0001–0004 in `docs/adr/`)

- **One modular monolith** in ASP.NET Core, with modules for: Tenancy and Restaurant profile, Menu, Ordering (Order, Round, Cart), Billing, Plan and finder, Staff and sign-in, Waiter Calls and Table Messages, Reports, Admin, and Media. A **worker** process from the same codebase runs scheduled jobs and media processing.
- **PostgreSQL**, via EF Core (Npgsql). **One database, one schema**: every tenant-owned row carries its Restaurant id; EF Core global query filters scope every query, and Postgres row-level security catches any query that slips past them. Cross-tenant data (finder, Plans, Area list, Khaidai Admin views) lives in the same schema.
- **SignalR** for every live update, with groups per Order, per Plan, and per Restaurant's Staff. The rule is **push a hint, reload the state**: a push only says something changed; on every (re)connect and every hint the client reloads the state over HTTP. Groups are keyed by Order, not Table, so moving an Order moves its phones.
- **Two frontends** sharing one TypeScript API client: a **Next.js Guest app**, server-rendered (public Restaurant page and Menu, finder, Plans, the Table flow), and a **React SPA built with Vite** for Staff and Khaidai Admin (Kitchen, Waiter, Cashier, Manager, Owner and Admin areas behind sign-in). The Staff app is an installable **PWA**.
- **Hangfire** with Postgres storage, in the worker, for scheduled and background jobs (listed below).
- **Hosting is undecided** (leaning Azure). Nothing may depend on a provider: object storage, CDN and edge protection sit behind interfaces, with local implementations for development and tests.
- **One injectable clock** for all time-dependent rules, so tests can move time.

### Identity and sign-in

- **Guest device token**: on first visit each phone gets a random 128-bit token in an httpOnly cookie, mirrored in local storage. It identifies the phone for joining an Order, guessing limits, spam limits (with the IP address), "Plans this phone has opened", and removing a phone. No fingerprinting, no Guest accounts.
- **Staff**: phone number + 4-digit PIN from any device; PINs stored only as a hash. Server-side sessions in an httpOnly cookie with a 30-day sliding window. **PIN step-up** before sensitive actions grants about 2 minutes. 5 wrong PINs lock the account for 5 minutes; **3 lockouts in a row lock it until its PIN is cleared**; lockouts are visible to Managers and Owners. A new or cleared account can be claimed (PIN chosen) only within 24 hours.
- **Khaidai Admin**: email + password + TOTP. No SMS anywhere in the system.

### Roles and permissions

| Action | Kitchen | Waiter | Cashier | Manager | Owner |
|---|---|---|---|---|---|
| See Rounds, Accept, ETA, Ready, Void a whole Round before Accept, mark Sold Out | ✓ | | | ✓ | ✓ |
| Void items (with reason, PIN) | ✓ | | ✓ | ✓ | ✓ |
| See Table Codes; send Table Messages | ✓ | ✓ | ✓ | ✓ | ✓ |
| Receive Waiter Calls and Bill requests; tap "Going" | | ✓ | ✓ | ✓ | ✓ |
| Submit Rounds for Guests | | ✓ | ✓ | ✓ | ✓ |
| Record Payments; move an Order to a free Table; remove a phone | | | ✓ | ✓ | ✓ |
| Discount, Clear Table, reopen a paid Bill, new Table Code, Menu, Tables, settings, Go live | | | | ✓ | ✓ |
| Manage Kitchen, Waiter and Cashier Staff | | | | ✓ | ✓ |
| Manage Managers and Owners | | | | | ✓ |
| Orders list | | | | Today only | Any date |

One Staff member can hold several Roles. Khaidai Admin is not a Restaurant Role.

### Restaurant, Tables and Go live

- A Restaurant has: names in Bangla and English, slug (Khaidai Admin only), Area (from the fixed list), address, phone, opening-hours text, logo, cover photo, default language, VAT rate (5%, 15% or none), "prices include VAT", service-charge percentage, business-day cut-off (default 04:00), escalation time (default 3 minutes), idle limit (default 3 hours), "listed in finder" (default on), Go live state, offline/suspended state, and media limits.
- Before Go live (or when taken offline), QR codes and the public link show "Opening soon" and the Restaurant isn't in the finder.
- A Table has a label, a **permanent** QR code (encoding a short URL for the Table), and a current **Table Code**. A deleted Table's QR shows "This table no longer exists". The QR-card PDF is made by the server.

### Table Code and joining

- 4 digits, always on, per Table. It **changes when the Table's Order closes** (paid or Clear Table); a Manager can regenerate it mid-visit.
- 5 wrong tries per phone, then 5 minutes' wait.
- Entering it joins the phone (device token) to the Table's open Order, or to the Order that the first Round will open, and the phone stays joined until the Order closes. A removed phone can't rejoin that Order.

### Menu

- Category: names in Bangla and English, order, colour, optional Serving Hours (start–end). Outside Serving Hours its items are greyed and can't be ordered at the Table, but can be added to a Plan.
- Menu Item: one Category; name (required in at least one language), short description, long description, ingredients, each in Bangla and English; price in **whole taka**; optional serves-N (number or range); tags from the fixed list (Vegetarian, Contains beef, Contains seafood, Contains nuts, spice 0–3); Hidden; Sold Out; Recommended (at most 5 per Restaurant); photos (first is the thumbnail); at most one video.
- Option Group: flat, pick-one or pick-several (optional maximum), required or optional. Option: names in both languages, whole-taka price addition, optional serves-N override.
- **Sold Out** applies to whole Menu Items only, and resets automatically at the business-day cut-off.
- Every Menu edit is recorded against who made it (Staff or Khaidai Admin). After Go live, edits show at once.

### Cart, Round and Order

- **Cart** lives on the phone; its contents are published to the Order so every phone at the Table sees it live ("Picking now"), but only its own phone changes or sends it.
- **A Cart line** is a Menu Item plus chosen Options, quantity, optional note (≤100 characters), and, when it came from a Plan, the name of who picked it.
- **A Round** has a client-generated id; sending is **idempotent** on that id, so a retry never duplicates. On arrival every line **freezes** its unit price (base + Options), Option names and note; later Menu edits never change it.
- An **Order** is opened by the first Round at a Table and closed when its Bill is paid or the Table is cleared.
- **Round statuses** as Guests see them: Sending (on the phone) → Waiting for kitchen (received) → Cooking · ~N min (Accepted, with ETA) → Ready. A Round the server never received shows Not sent → Retry. A Round Voided whole before Accept shows as removed by Staff. Accept, ETA change and Ready can be undone for about 10 seconds; after that only a Manager changes them.
- **Void** applies to a line (or a whole Round before Accept), needs a reason from the fixed list, a PIN step-up, and is recorded against the Staff member. A sent Round is never edited.
- **Moving an Order** to a free Table moves its SignalR group and phones.
- **"Your Table has already ordered N× of this"** counts non-Voided lines in the current Order.

### Limits (fixed by Khaidai)

- 1 Round per phone every 5 s; 30 lines per Round; a quantity of 20 per line; 15 phones per Order.
- 20 people per Plan; Plan Code guessing limited like the Table Code.
- One open Waiter Call per Table; a phone can call again 1 minute after the last call was answered.
- 5 Table Messages per Table every 10 minutes.

### Billing

- Money is stored in **integer poisha**. Menu prices are whole taka.
- **Subtotal** = sum over non-Voided lines of frozen unit price × quantity.
- **Discount** (Manager, whole Bill, percentage or fixed amount, with a reason) reduces the subtotal.
- **Service charge** = the Restaurant's percentage of (subtotal − Discount), shown as its own line.
- **VAT** is charged on (subtotal − Discount + service charge) at the Restaurant's rate, to 2 decimals. If "prices include VAT" is on, VAT is extracted as gross × R/(100+R) instead of added.
- **Rounding**: the total is rounded **down** to whole taka, shown as a visible rounding line.
- **Payments**: one or more, each cash or card with an amount; the Bill is paid when Payments reach the total.
- **Bill number**: a **gapless serial per Restaurant**, assigned at the moment of payment inside the paying transaction (locked counter row). A reopened Bill keeps its number. Clear Table assigns none.
- **Layout** maps onto the Mushak-6.3 fields (Restaurant name, address, BIN; Bill number; date and time; optional buyer name and BIN, required above Tk 25,000; per line description, quantity, unit price before tax, VAT rate, VAT amount, total including tax; grand total) but **never calls itself Mushak-6.3**. Optional VAT challan number field.
- Bill request: any phone at the Table; lights up the Table for Waiter, Cashier and Manager; every phone shows "Staff are coming". Rounds can still be sent until paid.
- After payment every phone shows the final Bill read-only; the phones' link to the Order ends.

### Plan and finder

- **Finder**: search by name (Bangla or English) using Postgres trigram matching, filtered by Area. Lists only Restaurants that are live, online, and listed. Each result carries the top Popular Menu Item.
- **Public Restaurant page** at `khaidai.app/r/<slug>`, server-rendered with link-preview metadata.
- **Plan**: an unguessable 128-bit id (in the Plan URL), a **6-character Plan Code** unique within its Restaurant without look-alike characters (0/O, 1/I), a name, its Restaurant, its people (display names, keyed by device token), and one Cart per person. Changes save themselves; the last change wins. Every change resets the **30-day** lifetime; the Plan shows its deletion date and is deleted by a scheduled job.
- A phone remembers the Plans it has opened (device token, server-side), so "Choose Plan" can list them for this Restaurant.
- **Choosing a Plan at the Table** (only after the Table Code; only a Plan for this Restaurant) copies every person's lines into the chooser's Cart, each marked with who picked it, at current prices. Lines for Menu Items that are Sold Out or outside Serving Hours become **disabled lines** (with their reason, never sent, not in the total, removable, re-enabled if the item becomes available before sending). Removed Menu Items are left out. A summary lists price changes, disabled items and removed items. The Plan is not used up.
- **Estimated Bill** for a Plan uses the same Billing calculation (no Discount), at today's prices; each person's section shows the plain sum of their own picks.
- The Restaurant sees nothing of a Plan until a Round is sent; Plans never count towards Popular.

### Popular and Recommended

- **Popular**, recalculated hourly per Restaurant: over a rolling 7 days, score = number of distinct **paid** Orders containing a non-Voided line of the item; Cleared Orders and Plans don't count; top 5 with at least 5 Orders each; Hidden items never qualify; Sold Out items keep the badge greyed.
- **Recommended**: up to 5 Menu Items picked by a Manager.
- The "Popular" chip lists both, each marked.

### Waiter Calls and Table Messages

- **Waiter Call**: from a joined phone; at most one open per Table; rings with a repeating sound on Waiter, Cashier and Manager screens (not Kitchen) until someone taps "Going", which records who; escalates to the Manager after the escalation time; the caller can cancel; closes when the Order closes. Guests see who called and then "A waiter is coming" (no Staff name).
- **Table Message**: from any Role to one Table; a fixed preset (Bangla and English) or free text up to 160 characters; delivered as a banner to every phone at the Table and kept in the Order's timeline, signed "from the Restaurant"; Guests can't reply.
- Both are in-app only: nothing reaches a phone whose page isn't open.

### Kitchen alerting

- Kitchen mode is full screen; "Start shift" unlocks audio and takes a screen wake lock. A heartbeat shows a loud banner when the device is offline or sound is blocked.
- New Rounds ring until Accepted. The **server** escalates a Round not Accepted within the escalation time to Manager screens, so escalation works even if the Kitchen device is dead.

### Reports

- **Orders list**: Orders by the **calendar day** (Bangladesh time, midnight to midnight) they were completed (Bill paid); reports ignore the business-day cut-off. Ranges: Today, Yesterday, custom. Each row: time completed, Table, Bill number, total, Payment method(s); tap opens the Bill. Header: count and sum. Today also shows open Orders as "In progress" with running totals; Cleared Orders appear as "Cleared, not paid" and are excluded from the sum. Owner: any range. Manager: Today only.

### Media

- Photos are cropped to a fixed shape and compressed in the browser before upload; video is trimmed to **15 s** in the browser.
- Originals go to object storage. The worker runs **ffmpeg** to make 360p and 480p H.264 MP4s, a poster frame (changeable by the Restaurant), and resized photo sizes in modern formats (thumbnails about 15–30 KB). Everything is served from a CDN. A video's original is kept only until its sizes and first poster are made, then deleted: later posters come from the 480p size, and a size added later would need the Restaurant to upload the video again. Photo originals are kept.
- Videos use `preload="none"`; the poster shows length and approximate size.
- Upload limits per Restaurant (photos per Menu Item, video allowed) are enforced on the server; lowering a limit keeps existing media.

### Scheduled and background jobs (Hangfire)

- Escalate a Round not Accepted, and a Waiter Call not answered, after the escalation time (delayed job, cancelled on Accept or "Going").
- Flag Idle Orders.
- Reset Sold Out at each Restaurant's business-day cut-off.
- Delete Plans 30 days after their last change.
- Recalculate Popular hourly.
- Process uploaded photos and video.
- Make Table QR-card PDFs.

### Guest app performance

- Built for 360 px Android phones in Chrome, also Opera and UC Browser; iOS works.
- Budgets: under about 150 KB for the first screen, about 70–100 KB of compressed JavaScript, under 500 KB for the first Menu screen with images.
- Cache the app shell and Menu on the phone; keep the Cart on the phone.

## Testing Decisions

- **A good test checks external behaviour only**: what a Guest, Staff member or Khaidai Admin can see through the system's public interfaces (responses, the Bill, the Orders list, live update hints). Tests never reach into internal classes, private methods or table layouts, so the internals can be refactored freely.
- **Primary seam: the backend's public HTTP API and SignalR hub.** The app is hosted in-process with a real PostgreSQL in a container. Test helpers act as each actor: a Guest phone with its device token, a signed-in Staff member in a given Role, Khaidai Admin. Nearly every rule is tested here, including:
  - Billing arithmetic (VAT added and VAT included, service charge, Discount, rounding down, poisha precision, gapless Bill numbers, reopened Bills keeping their number, Payments adding up);
  - Table Code joining, guessing limits, code change on close, regeneration, removed phones;
  - Rounds: idempotent retries, frozen prices, statuses, the 10-second undo, Voids and their reasons, moving an Order;
  - spam limits;
  - Plans: codes, links, 20-person limit, choosing at the Table, disabled lines, the change summary, another Restaurant's Plan refused;
  - Popular's counting rules;
  - Waiter Calls and Table Messages, including their limits;
  - the Orders list and its Today/Manager rules;
  - Go live, offline, finder listing and search;
  - Staff sign-in, PIN step-up, lockouts and Role permissions (every action checked against the Role table);
  - **tenant isolation**: no Restaurant ever sees another's data.
- **One injectable clock** behind that seam, and scheduled jobs that can be run on demand, so tests move time instead of waiting: escalation, Idle Orders, Sold Out reset, Plan deletion, Popular's window, Serving Hours, lockouts and the Waiter Call limit.
- **Thin browser tests (Playwright)** across both apps, only for journeys that need the UI:
  - scan → Table Code → send a Round → Kitchen Accepts → the Guest sees the ETA;
  - make a Plan → a friend joins → choose it at the Table;
  - ask for the Bill → record Payments → Paid;
  - Call Waiter → Going.

  These also check the page-weight budgets on a 360 px viewport.
- **No unit tests on internal classes.** The Bill calculation and similar logic are tested through the primary seam.
- **Prior art**: none; this is the first code in the repo. The prototypes on the branches `prototype/guest-journey` and `prototype/plan-screens` show the intended Guest screens (variant A in both).
- Builders work test-first (the `tdd` skill) at these seams.

## Out of Scope

- Cross-restaurant discovery: searching foods across Restaurants, network-wide trending, Restaurant ratings, Menu Item ratings.
- Pre-ordering: cooking before arrival, booking a Table, paying in advance. A Plan only moves the choosing before the visit.
- In-app payment (bKash, Nagad, cards). Bills are settled offline.
- Integration with existing POS systems; working with NBR fiscal software (EFD/SDC/PKI POS) or seeking NBR approval. The Khaidai Bill is not the official VAT receipt.
- Multi-branch chains (the model shouldn't rule them out).
- Takeaway and delivery.
- Guest accounts and loyalty.
- Merging Orders from two Tables, splitting an Order, splitting a Bill per Guest.
- Push notifications or SMS to Guests whose app isn't open.
- Subscription pricing and tiers.
- Khaidai Admin tools beyond those above (support tools, usage across Restaurants).
- A privacy and data-retention policy for Order history.
- Richer Owner reports: summaries by payment method and tax, cash-drawer close, audit lists, Menu Item sales, service figures, CSV export.
- The hosting choice (provider, region, storage, CDN, edge WAF).
- "Near me" in the finder.
- Kitchen ticket printers and routing Rounds to stations.
- Self-serve Restaurant signup and spreadsheet Menu import.
- Combo Menu Items that track their parts.
- A Served status.

## Further Notes

- **Assumption to confirm:** the service charge is calculated on the subtotal **after** the Discount. The decisions say only that VAT applies to "items − discount + service charge".
- **Assumption to confirm:** a Plan's Estimated Bill ignores Discounts (only Staff apply them, at the Table).
- **Assumption to confirm:** "prices include VAT" applies to Menu prices; service charge is then added on top and its VAT is also extracted from the gross.
- The Bangladesh VAT rates have changed back and forth, so they must stay a per-Restaurant setting, not constants. The research also flags the 2026 e-invoicing change as uncertain.
- First market: Bangladesh. There's no pilot Restaurant and no deadline, so stories can be sliced for a first usable demo (one Restaurant, one Table, one Round, Kitchen Accepts) before breadth.
- Supporting research: `research/bill-rules-bangladesh` and `research/guest-devices-bangladesh` branches.
