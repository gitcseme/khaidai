# 11: Escalation and Idle Orders

**What to build:** Nothing waits unnoticed: a Round not Accepted in time is raised on the Manager's screen, and Orders with no new Round for a long time are flagged. Introduces Hangfire in the worker.

**Blocked by:** 10 Kitchen: Accept, ETA, Ready

**Status:** ready-for-agent

- [ ] Hangfire with Postgres storage runs in the worker, and tests can run due jobs on demand
- [ ] A Round not Accepted within the Restaurant's escalation time (default 3 minutes) is raised on Manager screens; Accepting cancels it
- [ ] An Order with no new Round for longer than the idle limit (default 3 hours) is flagged as an Idle Order and never closed automatically
- [ ] Managers can change the escalation time and idle limit
- [ ] Tested by moving the injectable clock
