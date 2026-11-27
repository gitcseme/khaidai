# Khaidai

Multi-tenant SaaS that lets restaurant guests browse the menu and order from their table by scanning a QR code, and lets staff receive orders and settle the bill.

## Language

### Tenancy

**Restaurant**:
A business that subscribes to Khaidai and is one tenant of the platform; includes hotels that serve dine-in food.
_Avoid_: Hotel, shop, vendor, client

**Staff**:
A person working for a Restaurant who uses Khaidai to handle orders or bills, acting in a role such as kitchen or cashier.
_Avoid_: Waiter (as a system role), employee, admin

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

**Void**:
Staff removing a submitted item from an Order so it no longer counts toward the Bill.
_Avoid_: Cancel, delete, refund

**Bill**:
The itemised amount a Table owes at the end of its visit, settled with Staff.
_Avoid_: Invoice, check, receipt
