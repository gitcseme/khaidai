# 20: Menu video

**What to build:** Restaurants add one short video per dish, and Guests on mobile data play it only when they choose. See the spec's Media decisions.

**Blocked by:** 19 Menu photos

**Status:** ready-for-agent

- [ ] Khaidai Admin sets whether video is allowed per Restaurant (default off), enforced on the server
- [ ] At most one video per Menu Item, trimmed to 15 s in the browser; a filming tips screen
- [ ] The worker transcodes with ffmpeg to 360p and 480p H.264 MP4 and takes a poster frame; the Restaurant can change the poster
- [ ] Video comes first in the gallery; never autoplays or preloads; shows length and approximate size before the tap; starts muted
- [ ] Menu rows with a video show a ▶ marker
