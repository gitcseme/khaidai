# 17: Waiter Calls

**What to build:** A Guest taps "Call Waiter" and Staff come. See the spec's "Waiter Calls and Table Messages".

**Blocked by:** 09 One shared Order across phones; 11 Escalation and Idle Orders

**Status:** ready-for-agent

- [ ] A "Call Waiter" bell in the Guest app header on every tab; one tap, no reason to pick
- [ ] At most one open Waiter Call per Table; a second tap shows it's on its way; a phone can call again 1 minute after the last call was answered
- [ ] Every phone at the Table sees "Waiter called by <Guest>", then "A waiter is coming"; the caller can cancel
- [ ] The Table lights up with a bell and a repeating sound on Waiter, Cashier and Manager screens (not Kitchen) until someone taps "Going", recorded against them
- [ ] Not answered within the escalation time: escalated to the Manager
- [ ] An open Waiter Call closes when the Order closes
