# 01: Walking skeleton: one Round reaches the Kitchen

**What to build:** The thinnest path through every layer. A seeded Restaurant has one Table and one Menu Item. A Guest opens that Table's URL in the Guest app, adds the Menu Item to their Cart and sends a Round; a Kitchen screen in the Staff app sees the Round arrive live. This sets up the modular monolith, the worker, PostgreSQL, the test harness at the agreed seam, both frontends, the shared TypeScript API client, and SignalR with "push a hint, reload the state". See the spec's Architecture and Testing Decisions.

**Blocked by:** None (can start immediately)

**Status:** ready-for-agent

- [ ] ASP.NET Core monolith and worker run locally against PostgreSQL with EF Core migrations
- [ ] The test harness hosts the app in-process against a real Postgres in a container, with helpers to act as a Guest phone (device token) and as Staff, and an injectable clock
- [ ] Guest phones get an anonymous 128-bit device token (httpOnly cookie, mirrored in local storage)
- [ ] The Next.js Guest app shows the seeded Menu Item for the Table and sends a Round from the Cart
- [ ] A Round carries a client-generated id; resending the same id never creates a second Round (tested at the API seam)
- [ ] The first Round at a Table opens its Order; each sent line freezes its price
- [ ] The Vite Staff app shows a Kitchen screen that receives the Round live over SignalR and reloads state on reconnect
- [ ] One Playwright smoke test: a Guest sends a Round and the Kitchen screen shows it
