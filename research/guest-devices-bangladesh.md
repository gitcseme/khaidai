# Guest devices, browsers and network conditions in Bangladesh

Research question: what phones, browsers and mobile data conditions should the Guest web app (scan a table QR code, browse a photo-rich menu, place an order, no install) assume in Bangladesh?

Researched 2026-11-28. Every fact carries its source and the period the data refers to. **[uncertain]** marks figures that are secondary-sourced, conflicting, stale, or otherwise shaky.

## TL;DR: design constraints for the Guest web app

1. **Target Android + Chrome first.** About 93% of mobile web traffic is Android and about 85% is Chrome. iOS Safari is a small but real (~5–7%) premium segment. Opera and UC Browser together are ~8% and must not break.
2. **Design for a 360 CSS px wide viewport.** 360x800 is the single most common resolution (~17%). Almost all of the top resolutions are 360–412 px wide.
3. **Assume mid- and low-end Android hardware.** Budget brands (Xiaomi, Tecno, Infinix, Realme, Vivo, Oppo, Symphony, Walton) dominate. Expect slow CPUs and little RAM, so JavaScript cost matters as much as bytes.
4. **Assume 4G, but slow and inconsistent 4G.** Nearly all mobile internet subscriptions are 4G now (3G is about 1M and shrinking). Typical median download is in the low tens of Mbps, but performance inside a busy restaurant, at peak hour, during load shedding, can be far worse. Design for a "slow 4G / fast 3G" profile (~1.5–2 Mbps effective, 150–400 ms RTT).
5. **Do not rely on restaurant Wi-Fi.** It is common in urban cafes but password-gated and not guaranteed, and there is no data on it. The app must work fully on the guest's own mobile data.
6. **QR scanning with the default camera works on nearly all target devices.** That covers Android 9+ via the camera app or Google Lens, and iPhone Camera. Still print a short human-readable URL under each QR as a fallback.
7. **Page-weight budget (recommendation):** keep the first meaningful render to ≤ ~150 KB transferred, with ≤ ~70–100 KB of compressed JS. Keep the first menu screen, images included, to ≤ ~500 KB. Lazy-load everything else. Use responsive WebP or AVIF thumbnails of ~15–30 KB each.
8. **Tolerate flaky connections.** Persist the cart locally. Make order submission idempotent with automatic retry. Show explicit sent / pending / failed states. Cache the menu shell and data with a service worker so a dropped connection mid-browse does not blank the page.

## 1. Mobile OS, browser and vendor share

Source: StatCounter Global Stats, Bangladesh, mobile, **October 2026** (fetched 2026-11-28).

| Mobile OS | Share |
|---|---|
| Android | 92.72% |
| iOS | 7.22% |

https://gs.statcounter.com/os-market-share/mobile/bangladesh

| Mobile browser | Share |
|---|---|
| Chrome | 85.43% |
| Safari | 4.89% |
| Opera | 4.54% |
| UC Browser | 3.65% |
| Samsung Internet | 0.87% |
| Firefox | 0.36% |

https://gs.statcounter.com/browser-market-share/mobile/bangladesh

| Vendor | Share |
|---|---|
| Xiaomi | 19.22% |
| Samsung | 14.43% |
| Vivo | 12.31% |
| Oppo | 10.75% |
| Realme | 7.91% |
| Apple | 7.22% |

https://gs.statcounter.com/vendor-market-share/mobile/bangladesh

Notes:
- StatCounter measures **page views on sites running its tracker**, not devices or people. It over-represents heavier web users. **[uncertain]** Vendor rankings swing month to month: one search snippet showed Samsung at 26.36% in July 2026 and Xiaomi at 17.48% in August 2026.
- Sales data tells a more budget-heavy story. Per IDC Q3 2025 (as reported by Bangladeshi press, not the IDC primary), Tecno led shipments at 20.4%, ahead of Infinix (18.2%) and Xiaomi (14.9%) in a ~5M-unit quarter. Tecno and Infinix do not appear in StatCounter's top six, likely because of how StatCounter attributes user agents or because their users browse less. **[uncertain: secondary source]**
- "Opera" in StatCounter does not separate Opera Mini (server-side rendering, limited JS) from Opera for Android. **[uncertain]** We have not measured what share is Opera Mini in extreme-savings mode. The app should at least degrade to a readable menu there.

## 2. Screen sizes

Source: StatCounter, Bangladesh, mobile screen resolution (CSS px), **October 2026**.

| Resolution | Share |
|---|---|
| 360x800 | 16.95% |
| 393x873 | 5.88% |
| 385x854 | 5.44% |
| 360x806 | 4.66% |
| 412x915 | 4.08% |
| 384x832 | 3.53% |

https://gs.statcounter.com/screen-resolution-stats/mobile/bangladesh

Implication: lay out for 360 px wide first. A two-column photo grid gets ~170 px per card, so a 2x-DPR thumbnail needs only ~340–400 px of physical width.

## 3. Android versions and low-end devices

Source: StatCounter, Bangladesh, Android version share (mobile + tablet), **October 2026**.

| Android version | Share |
|---|---|
| 16 | 25.17% |
| 15 | 18.08% |
| 13 | 13.02% |
| 14 | 11.32% |
| 11 | 10.64% |
| 12 | 10.29% |
| (others, not shown) | ~11.5% |

https://gs.statcounter.com/os-version-market-share/android/mobile-tablet/bangladesh

- **[uncertain]** Android 16 at 25% only ~16 months after release looks high for a budget-heavy market. It may reflect how StatCounter parses user-agent strings: Chrome now freezes or reduces the Android version in the UA. Treat the exact version split with caution. The safe reading is that roughly 90% are on Android 11+ and about 10% are on 10 or older.
- Chrome on Android updates through the Play Store independently of the OS. So a modern evergreen Chrome is a reasonable baseline even on old Android versions. Android Go devices may ship lighter browsers.
- **Smartphone penetration:** BBS ICT Access and Use Survey 2025-26 (as reported by Bangladeshi press, **April–June 2026**): 75.1% of households have smartphone access, 99.0% have a mobile phone, and 59.2% of individuals aged 5+ use the internet. **[secondary source; BBS primary not fetched]**
- BTRC device-based figure (reported in press, date unclear): about 62% of devices in use are smartphones, most 4G-capable. **[uncertain: no primary seen]**
- GSMA (press release, **10 Sep 2025**): 4G reaches 99% of the population, but only 46% of citizens use mobile internet. Device cost and high handset duties are cited as barriers. https://www.gsma.com/newsroom/press-release/high-spectrum-fees-risk-slowing-bangladeshs-digital-future-new-gsma-study-finds/
- **Low-end share: no authoritative number found.** There is no StatCounter or GSMA breakdown of RAM or price tier for Bangladesh. The indirect evidence all points to a large budget segment: shipment leaders Tecno and Infinix, the GSMA device-cost barrier, and the popularity of sub-BDT 15,000 phones in retail guides. **[uncertain]** Our working assumption is that a meaningful minority of guests (perhaps 30%+) use phones with ≤ 4 GB RAM and slow CPUs, similar to a Moto G4 / low-end Android Lighthouse profile.

## 4. Mobile network: technology mix and speed

### Subscriptions (BTRC, via BSS state news agency)

- **August 2026:** 4G subscriptions 122.71M, up from 113.49M in January 2026. 3G subscriptions 1.05M, down from 2.12M. Mobile internet subscriptions 122.26M. (BSS, 24 Sep 2026, citing BTRC.) https://www.bssnews.net/others/427842
  - **[uncertain]** 4G subscriptions exceeding mobile internet subscriptions implies the two counts are defined differently, for example "4G-registered SIMs" versus "active data users". Another BSS report labels the same 3G figure as July.
- **September 2026:** total internet subscriptions 137.81M, mobile internet 122.26M, fixed (ISP + PSTN) 15.55M, total mobile subscribers 191.39M. (BSS, 12 Nov 2026, citing BTRC.) https://www.bssnews.net/special-stories/445124
- Robi decommissioned 3G in 2024 and runs 4G + 2G. GP and Banglalink still run some 3G (press reports, 2026). In practice, a phone that loses 4G drops to **2G (EDGE)**, not 3G, on some networks. That is effectively unusable for a photo menu.

### Speeds

- **Ookla Speedtest Global Index:** Bangladesh ranked **91st of 103** countries for mobile speed in **February 2026**, per a World Bank atlas citing Ookla (Financial Express, 4 Aug 2026). The article gives an *average* of 43 Mbps, not a median. https://thefinancialexpress.com.bd/national/bangladesh-ranks-91st-in-mobile-internet-speed-says-wb
  - **[uncertain]** speedtest.net could not be fetched directly. Earlier Ookla medians reported in press were about **24 Mbps down / 11 Mbps up** (early 2024). The current median is unverified.
- **Opensignal:** the February 2024 report (data from late 2023) gave Download Speed Experience of Banglalink 20.9, Grameenphone 19.1, Robi 17.1 and Teletalk 5.2 Mbps. The February 2025 report (data Oct–Dec 2024) gave 4G Availability (share of time on 4G) of Banglalink 90.4%, GP 90.2%, Robi 86.6% and Teletalk 75.1%. https://insights.opensignal.com/reports/2025/02/bangladesh/mobile-network-experience
  - **[uncertain]** Opensignal pages returned HTTP 403 to direct fetch. These figures come from search-engine extracts of the report pages. The January 2026 report (data Oct–Dec 2025) exists and adds 5G awards, but its 4G figures were not retrieved.
- **Reading:** medians of ~20 Mbps hide a long tail. Users are off 4G about 10% of the time. Teletalk is far slower. BTRC's own July 2025 drive test reportedly exposed a "gap between 4G promise and reality" (Daily Star headline; body not retrieved). Indoor reception in ground-floor or basement restaurants and peak-hour cell congestion will push many real sessions well below the median.

### Reliability and outages

- **Load shedding, 2026:** Daily Star (2026, paywalled; facts from a search extract) reported mobile signals weakening as blackouts and fuel shortages spread. Only about 25% of towers have fixed generators, and AMTOB warned operations could not be sustained without intervention. **[uncertain: article body not retrieved, exact date unknown]**
- **Weather:** Cyclone Remal (May 2024) took about 22,000 towers offline through pre-emptive power cuts (Financial Express). Storms regularly knock out 5,000+ towers (Daily Star / TBS, various dates).
- **Government shutdowns:** mobile internet was cut nationally in July–August 2024 during the protests (Internet Society Pulse). https://pulse.internetsociety.org/shutdowns/bangladesh-government-shuts-down-mobile-internet-again-amidst-protests
- Implication: brief drops and multi-second stalls are normal, not edge cases.

### Data cost

- **[uncertain / stale]** Retail data averaged about Tk 33/GB in 2022 (Daily Star, citing Cable.co.uk). A 2025 Future Startup piece reports Tk 16–143/GB depending on the pack. GSMA (Sep 2025) calls Bangladeshi data "among the most affordable in Asia Pacific". At ~Tk 20–30/GB, a 5 MB menu session costs about Tk 0.1–0.15. Cost is not the binding constraint; **time to first useful screen is**. Many users sit on small time-limited packs, though, and are sensitive to apps that feel heavy.

## 5. Restaurant Wi-Fi norms

- **No authoritative source found.** There is no BTRC, GSMA or industry survey of Wi-Fi availability in Bangladeshi restaurants. **[uncertain]**
- Anecdotally (not verified), mid- and upper-range cafes and restaurants in Dhaka and Chattogram often offer password-protected Wi-Fi on request. Budget eateries often do not. Restaurant Wi-Fi typically shares one consumer-grade broadband line (fixed broadband is 15.55M subscriptions nationally, Sep 2026, BTRC via BSS), and power cuts take the router down unless it is on UPS.
- Implication: asking guests to join Wi-Fi before ordering adds friction and a dependency on restaurant IT. **The Guest app must assume the guest's own mobile data.** Wi-Fi is a bonus. Avoid captive portals or anything that blocks the first QR load.

## 6. QR scanning in default camera apps

- **Android:** Google's own help article (android.com, dated 10 Jun 2026) describes scanning via the built-in camera app, the Quick Settings QR scanner tile, and Google Lens. It gives no minimum version. https://www.android.com/intl/en_in/articles/how-do-you-scan-qr-codes-on-android/
  - Third-party guides (Android Central, Uniqode, etc.) put native camera QR support at **Android 9+**, some at 8+. OEM camera apps (Xiaomi, Samsung, Vivo, Oppo, Tecno) generally include a scanner, and Google Lens is preinstalled on Play-certified phones. **[uncertain: exact cutoff not from an official source]** Given ~90% on Android 11+ (StatCounter), default-camera scanning should work for the large majority.
- **iPhone:** Apple Support documents scanning QR codes in the Camera app, plus a Code Scanner in Control Center. The guide exists for iOS 13 and later and is long-standing. https://support.apple.com/guide/iphone/scan-a-qr-code-iphe8bda8762/ios
- QR codes are already familiar in Bangladesh through Bangla QR and MFS payments (bKash and Nagad merchant QR), so guests broadly know how to scan. **[uncertain: no adoption survey retrieved]**
- Implications: keep QR URLs short, so codes are low-density and scan easily under dim restaurant lighting. Print the short URL and table code under the QR as a typed fallback. Laminate or matte-finish codes to avoid glare.

## 7. Implications: page weight, images, flaky networks

These are recommendations derived from the facts above, not sourced facts.

**Reference profile for testing:** a low-end Android phone (4x CPU throttle in DevTools) on Chrome at 360x800, on a "Slow 4G" or "Fast 3G" network (~1.6 Mbps down, ~150–300 ms RTT). Spot-check on UC Browser and Opera.

**Page-weight budget:**
- Critical path (HTML + CSS + JS needed to show the restaurant name, categories and first items): ≤ ~150 KB compressed. At 1.6 Mbps that is ~1 s of transfer plus RTTs.
- JavaScript: ≤ ~70–100 KB gzip/brotli for the initial route. JS parse and execute time on low-end CPUs is the hidden cost. Prefer server rendering or static HTML for the menu, with progressive enhancement for the cart.
- First screen including images: ≤ ~500 KB. A full menu browse session should stay ≤ ~2–3 MB.
- Fonts: use system fonts, or one subset web font with `font-display: swap`. Bangla script fonts are large, so subset or rely on the system Noto Sans Bengali.

**Image delivery:**
- Serve responsive images (`srcset`/`sizes`) sized for 360–412 CSS px at 2x DPR. List thumbnails should be ~320–400 px wide at ~15–30 KB. Detail images should be ~720–800 px wide at ≤ ~80–120 KB.
- Use AVIF with a WebP fallback, through an image CDN or transform service so restaurant-uploaded photos (often multi-MB phone shots) never reach guests at original size.
- Use `loading="lazy"` below the fold, explicit width and height to avoid layout shift, and a tiny blurred or solid-colour placeholder.
- Text must be readable before images load: names, prices and descriptions are never baked into images.

**Tolerance of flaky connections:**
- A service worker caches the app shell and the last-fetched menu for the restaurant. Revisits and reloads mid-meal should be instant.
- Keep the cart in local storage so it survives reloads, tab kills (common on low-RAM phones) and connection drops.
- Order submission is **idempotent**: a client-generated order ID, automatic retry with backoff, and the server deduplicates. This prevents double orders when a guest taps twice on a stalled request.
- Show explicit order states (sending, received by kitchen, failed – retry). Never leave a guest unsure whether an order went through, and give staff a fallback ("tell your waiter").
- Use short request timeouts with a visible retry, rather than spinners that hang for 30+ s.
- Status updates: prefer polling or SSE with reconnect over a fragile long-lived WebSocket, or at least reconnect aggressively.

## Open uncertainties

1. **Current Ookla median mobile speed** (2026) was not fetched from the primary source. Only the rank (91/103, Feb 2026) and older medians (~24 Mbps, 2024) are available.
2. **Latest Opensignal 4G figures** (Jan 2026 report) were not retrieved because of a 403. The numbers used are from the Feb 2024 and Feb 2025 reports.
3. **Android version split:** StatCounter's 25% on Android 16 is suspicious and may be a user-agent artefact.
4. **Low-end device share:** there is no direct measurement (RAM or price tier). Field analytics after launch should replace the assumption.
5. **Opera Mini / UC "lite" modes** may strip JS. Their share inside the 4.5% Opera and 3.7% UC is unknown.
6. **Restaurant Wi-Fi prevalence:** no data at all. A quick survey of pilot restaurants would settle it.
7. **2026 load-shedding impact** on mobile networks is reported in paywalled press only. Severity and duration are unclear.
8. BBS, BTRC device-share and IDC figures are taken from press reports of those sources, not the primary publications.
