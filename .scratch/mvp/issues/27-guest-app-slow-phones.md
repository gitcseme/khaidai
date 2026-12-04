# 27: Guest app on slow phones

**What to build:** The Guest app stays fast and usable on a budget Android phone over patchy 4G. See the spec's "Guest app performance".

**Blocked by:** 09 One shared Order across phones; 19 Menu photos

**Status:** ready-for-agent

- [ ] The app shell and the Menu are cached on the phone; the Cart survives a refresh
- [ ] A Round the server never received shows "Not sent" with Retry; a retry never duplicates it
- [ ] Playwright checks on a 360 px viewport: under about 150 KB for the first screen, about 70–100 KB of compressed JavaScript, under 500 KB for the first Menu screen with images
- [ ] Works in Chrome on Android, and the main flow is checked in an Opera-like and a UC-like setup where possible
