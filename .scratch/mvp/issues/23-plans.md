# 23: Plans from a distance

**What to build:** A group plans what to eat from home: someone starts a Plan, shares it, and everyone picks live. Follows variant A of the Plan prototype (branch `prototype/plan-screens`). See the spec's "Plan and finder".

**Blocked by:** 21 Restaurant profile, Go live and the public page; 06 Option Groups, line notes and frozen Round lines; 13 The Bill on every phone, and Ask for the Bill

**Status:** ready-for-agent

- [ ] The first "+ Plan" opens "Start a Plan" (prefilled Plan name, display name), then the share sheet: Plan URL, Plan Code shown large, WhatsApp, Messenger, Copy link
- [ ] Plan id is an unguessable 128-bit value; Plan Code is 6 characters, unique within its Restaurant, without look-alike characters
- [ ] Opening a Plan URL shows "Join <Plan name>" with who is already picking, asks for a display name, and lands on the Plan tab
- [ ] Menu · Plan tabs; the Plan tab shows name, Restaurant, people, Plan Code, "Available until <date> · changes save themselves"
- [ ] One section per person, mine first, live; line prices; my quantity controls; "+ Me too" and "Copy all to mine" for others; each person's plain total
- [ ] One Estimated Bill for the whole Plan using the Billing calculation at today's prices
- [ ] Categories outside Serving Hours can still be added; at most 20 people per Plan; the last change wins
- [ ] Every change resets the 30-day lifetime; a scheduled job deletes expired Plans (tested by moving the clock)
