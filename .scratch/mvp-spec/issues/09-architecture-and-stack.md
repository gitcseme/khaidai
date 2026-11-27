# Architecture and stack

Type: grilling
Status: open
Blocked by: 01, 02, 08
Map: [Khaidai MVP spec](../map.md)

## Question

What is the MVP architecture? With a .NET backend as a given: which database (Postgres is the leaning, choice must be justified), how tenants are isolated, how Rounds reach Staff in real time (e.g. SignalR vs polling), how Menu photos are stored and served, which frontend framework (React SPA vs Next.js, decided on need such as SEO or page weight), and where it is hosted.

## Comments

- From Guest journey: **Menu Item video is in the MVP.** Restaurants upload it, and Guests on budget phones over patchy 4G play it only when they tap. The architecture must cover video upload, compression into small mobile versions, a poster frame, and serving from a CDN, as well as photos. Every phone at a Table also needs live updates: Round status, ETA, Voids, Bill requested, and "picking now".
