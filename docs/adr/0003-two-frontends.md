# Two frontends: Next.js for Guests, a Vite SPA for Staff

The Guest side has public pages that must be found by search engines and previewed on Facebook and Google Maps (`khaidai.app/r/<slug>`). It is also used on 360 px budget phones over flaky 4G. So the Guest app is **Next.js, server-rendered**: real HTML and a small first load. The Staff side (Kitchen, Cashier, Manager, Owner, Khaidai Admin) sits behind sign-in, needs no SEO and runs for hours on a tablet, so it is a plain **React SPA built with Vite**. Both share one TypeScript API client against the .NET API.

## Considered Options

- **One Next.js app for everything**: one codebase, but the Staff side gains nothing from server rendering and pays for its complexity.
- **One Vite SPA for everything**: public Menus would be invisible to search engines and link previews, and the first load on budget phones would be heavier.
