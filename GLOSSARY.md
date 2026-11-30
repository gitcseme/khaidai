# Khaidai

Multi-tenant SaaS that lets restaurant guests browse the menu and order from their table by scanning a QR code, and lets staff receive orders and settle the bill.

## Language

### Tenancy

**Restaurant**:
A business that subscribes to Khaidai and is one tenant of the platform; includes hotels that serve dine-in food.
_Avoid_: Hotel, shop, vendor, client

**Staff**:
A person working for a Restaurant who uses Khaidai to handle orders or bills, acting in one or more Roles.
_Avoid_: Waiter (as a system role), employee, admin

**Role**:
What a Staff member is allowed to do: Kitchen, Cashier or Manager. One Staff member may hold several.
_Avoid_: Waiter, permission group, position

### Dining

**Table**:
A numbered seating place inside a Restaurant, identified to guests by its QR code.

**Guest**:
A person seated at a Table who browses and orders through their phone.
_Avoid_: Customer, user, diner

### Menu

**Menu**:
The full set of food and drink a Restaurant offers, organised into Categories.
_Avoid_: Catalog, catalogue

**Category**:
A named grouping of Menu Items within a Menu, such as starters or drinks.

**Menu Item**:
One orderable dish or drink, with its price, photos, ingredients and how many people it serves.
_Avoid_: Recipe, food, product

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
A Menu Item Kitchen has marked as unavailable for the rest of the business day; Guests can't add it to a Cart.
_Avoid_: Out of stock, unavailable, disabled

**Plan**:
The Menu Items a group picks together for one Restaurant before they arrive, shared by a link; once they are seated it becomes what they send to the kitchen. The Restaurant sees nothing of it until then.
_Avoid_: Pre-order, wishlist, saved cart, shortlist

**Void**:
Staff removing a submitted item from an Order so it no longer counts toward the Bill.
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

**Idle Order**:
An open Order with no new Round for longer than the Restaurant's idle limit; flagged to Staff, never closed automatically.
_Avoid_: Stale order, abandoned order
