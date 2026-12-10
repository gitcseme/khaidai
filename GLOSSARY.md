# Khaidai

Multi-tenant SaaS that lets restaurant guests browse the menu and order from their table by scanning a QR code, and lets staff receive orders and settle the bill.

## Language

### Tenancy

**Restaurant**:
A business that subscribes to Khaidai and is one tenant of the platform; includes hotels that serve dine-in food.
_Avoid_: Hotel, shop, vendor, client

**Staff**:
A person working for a Restaurant who uses Khaidai to handle orders or bills, acting in one or more Roles.
_Avoid_: Employee, admin

**Khaidai Admin**:
A person on the Khaidai team who manages Restaurants on the platform: creating them, taking them offline, and setting how many photos and whether video each may upload.
_Avoid_: Admin (alone), super admin, operator

**Role**:
What a Staff member is allowed to do: Kitchen, Waiter, Cashier, Manager or Owner. One Staff member may hold several.
_Avoid_: Permission group, position

**Waiter**:
The Role that serves Tables: answers Waiter Calls and Bill requests, submits Rounds for Guests and sends Table Messages, but takes no Payments and makes no Voids or Discounts.
_Avoid_: Server, steward, bearer

**Owner**:
The Role that can do everything a Manager can, and also see the Restaurant's sales history and reports and manage its Managers.
_Avoid_: Admin, proprietor, super user

**Go live**:
A Restaurant opening itself to Guests. Before it, its QR codes and public Menu link show "Opening soon" and it isn't listed in the finder.
_Avoid_: Publish, launch, activate

**Area**:
The part of a city a Restaurant is in, picked from a fixed list (such as Dhaka › Dhanmondi); Guests filter the finder by it.
_Avoid_: Location, zone, neighbourhood

### Dining

**Table**:
A numbered seating place inside a Restaurant, identified to guests by its QR code.

**Table Code**:
A short code, changed after every visit, that Staff give to Guests so they can order at a Table.
_Avoid_: PIN, password, table password

**Guest**:
A person who browses a Restaurant's Menu on their phone, either seated at a Table to order or from a distance to build a Plan.
_Avoid_: Customer, user, diner

### Menu

**Menu**:
The full set of food and drink a Restaurant offers, organised into Categories.
_Avoid_: Catalog, catalogue

**Category**:
A named grouping of Menu Items within a Menu, such as starters or drinks. Every Menu Item belongs to exactly one Category.

**Serving Hours**:
The time window in which a Category's Menu Items can be ordered, such as breakfast from 7:00 to 11:00.
_Avoid_: Time slot, availability window

**Menu Item**:
One orderable dish or drink, with its price, photos, ingredients and how many people it serves.
_Avoid_: Recipe, food, product, combo (a set menu is just a Menu Item)

**Popular**:
A Menu Item among the Restaurant's most ordered over the past week, counted by the paid Orders that included it.
_Avoid_: Trending, best seller, top item

**Recommended**:
A Menu Item a Manager has chosen to highlight to Guests, such as a chef's special.
_Avoid_: Featured, chef's pick, promoted

**Option Group**:
A named question a Guest answers about a Menu Item, such as Portion, Spice or Extras; either pick one or pick several, and required or optional.
_Avoid_: Modifier group, variant, customisation

**Option**:
One answer within an Option Group, such as Full or Extra egg, which may add to the Menu Item's price.
_Avoid_: Modifier, add-on, choice

### Ordering and billing

**Order**:
Everything one Table orders during a single visit; open from the first Round until its Bill is settled, then closed.
_Avoid_: Tab, ticket, cart

**Round**:
One submission of Menu Items added to a Table's open Order, prepared and timed by the kitchen as a unit.
_Avoid_: Order (for a single submission), batch, add-on

**Cart**:
The Menu Items a Guest has picked on their own phone but not yet submitted as a Round. The whole Table can see it as it changes, but only its Guest can change or send it.
_Avoid_: Basket

**Accept**:
Kitchen taking on a submitted Round and giving it an ETA; from then until it is Ready, the Round is cooking.
_Avoid_: Confirm, approve

**ETA**:
Kitchen's estimate of how many minutes until a Round is Ready, shown to the Table as a countdown.
_Avoid_: Wait time, prep time

**Ready**:
The last status of a Round: Kitchen has finished it and it can be taken to the Table.
_Avoid_: Served, done, complete

**Sold Out**:
A Menu Item Kitchen has marked as unavailable for the rest of the business day; Guests can't add it to a Cart, and a Cart line for it (brought in by a Plan) can't be sent.
_Avoid_: Out of stock, unavailable, disabled

**Plan**:
The Menu Items a group picks together for one Restaurant before they arrive, shared by a link; once they are seated it becomes what they send to the kitchen. The Restaurant sees nothing of it until then.
_Avoid_: Pre-order, wishlist, saved cart, shortlist

**Plan Code**:
The short code that brings back a Plan at its Restaurant.
_Avoid_: Plan ID, plan password

**Void**:
Staff removing a submitted item from an Order so it no longer counts toward the Bill; before the Kitchen Accepts a Round, Staff may Void the whole Round.
_Avoid_: Cancel, delete, refund

**Bill**:
The itemised amount a Table owes at the end of its visit, settled with Staff.
_Avoid_: Invoice, check, receipt

**Discount**:
A reduction a Manager applies to a whole Bill, as a percentage or a fixed amount, with a reason.
_Avoid_: Offer, coupon, promotion

**Payment**:
One amount taken at the counter toward a Bill, by cash or card; a Bill is paid when its Payments add up to its total.
_Avoid_: Transaction, settlement

**Clear Table**:
A Manager closing an Order without its Bill being paid, such as after a walk-out or a test Order.
_Avoid_: Cancel Order, reset table

**Reopen**:
A Manager taking back a paid Bill to correct it, with a reason: it keeps its Bill number, its Payments no longer count toward it, and it is settled again at the counter.
_Avoid_: Unpay, refund, void (a Bill)

**Idle Order**:
An open Order with no new Round for longer than the Restaurant's idle limit; flagged to Staff, never closed automatically.
_Avoid_: Stale order, abandoned order

**Waiter Call**:
A Guest asking for Staff to come to their Table; a Table has at most one open at a time, and it ends when a Staff member answers it or the Order closes.
_Avoid_: Call Waiter (that is the button), service request, ping

**Table Message**:
A message from the Restaurant to every phone at one Table; Guests can read it but not reply.
_Avoid_: Notification (alone), chat, announcement
