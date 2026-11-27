# Guest devices and networks in Bangladesh

Type: research
Status: resolved
Blocked by: —
Map: [Khaidai MVP spec](../map.md)

## Question

What phones, browsers, and mobile data conditions should the Guest web app assume in Bangladesh? Research smartphone and browser market share, typical Android versions and low-end device share, mobile data speeds (3G/4G coverage), restaurant Wi-Fi norms, QR-scanning support in default camera apps, and what that implies for page weight, image delivery, and offline tolerance.

## Answer

Findings: `research/guest-devices-bangladesh.md` on the branch `research/guest-devices-bangladesh` (pushed, never merged).

- Assume Android and Chrome: roughly 93% of phones are Android and Chrome has roughly 85% of mobile browsing. The app must also work in Opera and UC Browser. iOS is about 7%.
- Design for a 360 px wide screen first, on budget phones (Xiaomi, Samsung, Vivo, Oppo, Tecno, Infinix). The amount of JavaScript matters as much as download size.
- Assume slow, patchy 4G: Bangladesh ranks 91st of 103 countries on Ookla, and phones are off 4G about 10% of the time. There is no data on restaurant Wi-Fi, so assume the guest's own mobile data.
- Default camera apps on Android and iPhone scan QR codes. Print a short URL under each QR code as a fallback.
- Recommended budgets (a recommendation, not a sourced fact): under about 150 KB for the first screen, about 70–100 KB of compressed JavaScript, under 500 KB for the first menu screen with images, and thumbnails of 15–30 KB in AVIF or WebP.
- Cope with dropped connections: cache the app shell and menu, keep the Cart on the phone, give each Round an ID so a retry can't create a duplicate, and show clearly whether a Round is sending, received or failed.
- Uncertain: current median speeds, the share of low-end phones, and the share of Opera Mini and UC lite modes that may strip JavaScript.
