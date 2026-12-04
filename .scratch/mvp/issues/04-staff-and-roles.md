# 04: Managing Staff and Roles

**What to build:** Owners and Managers run their team in the Staff app: add Staff with Roles, clear PINs, deactivate people, and see lockouts. Introduces the Waiter Role. See the spec's Role table.

**Blocked by:** 03 Khaidai Admin, Restaurants and tenant isolation

**Status:** ready-for-agent

- [ ] Five Roles: Kitchen, Waiter, Cashier, Manager, Owner; a Staff member can hold several
- [ ] Managers add, remove and clear the PINs of Kitchen, Waiter and Cashier Staff; only Owners do this for Managers and Owners
- [ ] The last active Owner can't be removed
- [ ] Deactivating a Staff member keeps their history
- [ ] Managers and Owners see accounts locked out after wrong PINs
