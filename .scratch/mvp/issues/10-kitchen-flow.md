# 10: Kitchen: Accept, ETA, Ready

**What to build:** The Kitchen runs its queue on a wall tablet and Guests follow each Round's status and ETA. See the spec's "Kitchen alerting" and "Cart, Round and Order".

**Blocked by:** 02 Staff sign-in with phone number and PIN

**Status:** ready-for-agent

- [ ] The Staff app is an installable PWA with a full-screen Kitchen mode; "Start shift" unlocks sound and takes a screen wake lock
- [ ] A loud banner shows when the device is offline or sound is blocked
- [ ] New Rounds ring until Accepted, in one queue
- [ ] Kitchen Accepts a whole Round with an ETA preset (10 / 15 / 20 / 30 / 45 min), changes the ETA later, and marks it Ready
- [ ] Accept, ETA changes and Ready can be undone for about 10 seconds; after that only a Manager changes them
- [ ] Kitchen can Void a whole Round before Accepting it (with a reason)
- [ ] Guests see Sending → Waiting for kitchen → Cooking · ~N min → Ready, with ETA changes and notices on Accept and Ready
