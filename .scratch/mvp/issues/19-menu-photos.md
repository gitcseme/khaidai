# 19: Menu photos

**What to build:** Managers photograph dishes with their phone and Guests see sharp, small photos. See the spec's Media decisions.

**Blocked by:** 05 Menu editor and the bilingual Guest Menu

**Status:** ready-for-agent

- [ ] Upload from camera or gallery in the Menu editor; cropped to a fixed shape and compressed in the browser
- [ ] Originals stored through a storage interface (local implementation for dev and tests); the worker makes resized sizes in modern formats (thumbnails about 15–30 KB)
- [ ] Photos served through a CDN-style URL scheme behind an interface
- [ ] Khaidai Admin sets each Restaurant's maximum photos per Menu Item (default 3, up to 10), enforced on the server; lowering it keeps existing photos
- [ ] The first photo is the Menu thumbnail; no photo shows the item's initials on the Category colour
- [ ] Swipeable gallery on the detail page
