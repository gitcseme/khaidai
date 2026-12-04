# 02: Staff sign-in with phone number and PIN

**What to build:** Staff sign in to the Staff app with phone number and 4-digit PIN from any device, and every Staff action is checked against their Roles. The Kitchen screen moves behind sign-in. See the spec's "Identity and sign-in" and the Role table (ADR 0004).

**Blocked by:** 01 Walking skeleton: one Round reaches the Kitchen

**Status:** ready-for-agent

- [ ] A Staff account without a PIN can be claimed within 24 hours by choosing a 4-digit PIN; after that it can't
- [ ] PINs are stored only as a hash and never shown
- [ ] Server-side sessions in an httpOnly cookie with a 30-day sliding window; a shared device stays signed in
- [ ] PIN step-up before sensitive actions grants about 2 minutes
- [ ] 5 wrong PINs lock the account for 5 minutes; 3 lockouts in a row lock it until its PIN is cleared (tested by moving the clock)
- [ ] Permission checks by Role (Kitchen, Waiter, Cashier, Manager, Owner) at the API; a Staff member can hold several Roles
- [ ] The Kitchen screen requires a signed-in Staff member with the Kitchen Role
