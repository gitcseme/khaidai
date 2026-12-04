# 03: Khaidai Admin, Restaurants and tenant isolation

**What to build:** Khaidai Admin signs in to a back office and creates a Restaurant with its slug and its first Owner, who can then sign in. Every Restaurant's data is isolated from every other's. See ADR 0002.

**Blocked by:** 02 Staff sign-in with phone number and PIN

**Status:** ready-for-agent

- [ ] Khaidai Admin signs in with email, password and TOTP (authenticator app)
- [ ] Admin creates a Restaurant (names in Bangla and English, slug) and its first Owner (name, phone number); the Owner claims the account by choosing a PIN
- [ ] Every tenant-owned row carries its Restaurant id; EF Core global query filters scope every query
- [ ] Postgres row-level security blocks cross-tenant reads even when a filter is missed
- [ ] Isolation tests: Staff of one Restaurant can't see or change another's data through any endpoint added so far
