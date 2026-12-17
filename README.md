# Khaidai

Guests scan a Table's QR code, browse the Menu and send Rounds to the kitchen; Staff run the Restaurant from one web app. Spec: [`.scratch/mvp/spec.md`](.scratch/mvp/spec.md). Build tickets: GitHub Issues.

## Layout

- `backend/`: ASP.NET Core modular monolith (`Khaidai.Api`), the worker (`Khaidai.Worker`), shared modules and EF Core (`Khaidai.Core`), and the API tests (`Khaidai.Api.Tests`).
- `web/`: npm workspace with the Next.js Guest app (`guest`), the Vite Staff app (`staff`), the shared TypeScript API client (`api-client`) and the Playwright tests (`e2e`).

## Run it locally

Needs the .NET 10 SDK, Node 24 and Docker.

```sh
docker compose up -d postgres                                    # local database
dotnet run --project backend/src/Khaidai.Api --launch-profile http # API on :5080 (migrates and seeds a demo Restaurant)
dotnet run --project backend/src/Khaidai.Worker                  # worker: raises late Rounds, makes photo and video sizes (start the API first)
cd web && npm install && npm run dev:guest                        # Guest app on :3000 → http://localhost:3000/t/demo-7
cd web && npm run dev:staff                                       # Staff app on :5173 → http://localhost:5173/kitchen (demo Kitchen: 01700000007, demo Manager for /menu and /team: 01700000001, demo Owner for /orders on any day: 01700000009, PIN 1234 for all)
```

The back office is at http://localhost:5173/admin, where Khaidai Admin can also edit any Restaurant's Menu. In Development the first Khaidai Admin is `admin@khaidai.local` with password `khaidai demo admin`; add the key `JBSWY3DPEHPK3PXP` to an authenticator app for the codes.

### Run a second checkout side by side

To run a second checkout, such as a git worktree, next to the first one, give it its own ports and database. Create a `.env.local` file at the root of that checkout:

```sh
KHAIDAI_API_PORT=7146
KHAIDAI_GUEST_PORT=3146
KHAIDAI_STAFF_PORT=5246
KHAIDAI_DATABASE=khaidai_46
```

The API, the worker, both web apps and the e2e tests read this file; the API creates and seeds the database on first start. The file is gitignored. Without it, the apps use ports 5080, 3000 and 5173 and the `khaidai` database. All checkouts share the one Postgres container: `docker compose up -d postgres` finds it from any of them.

### Uploaded media

Menu photos go to the local media store until hosting is decided. In Development, the API and the worker share the `.media` folder at the root of the checkout, which is gitignored, so each checkout keeps its own. The worker makes each photo's sizes within a few seconds, so run it as well when you try photos out. Elsewhere, set `Media:LocalRoot` to the folder to use. To serve media from a CDN instead of the API, set `Media:BaseUrl` to the CDN's address.

Menu videos need ffmpeg: the API reads each upload with `ffprobe`, and the worker makes its 360p and 480p sizes and its poster. In Development and in the API tests, both run ffmpeg in Docker from the image `Media:Ffmpeg:DockerImage` names (`jrottenberg/ffmpeg:7.1-alpine`), so you need nothing but Docker; the first video pulls the image. Elsewhere, leave that setting out and install ffmpeg on the machine, for example with `apt-get install ffmpeg` in a Linux image. Khaidai Admin allows video per Restaurant in the back office; it starts off.

### The first Khaidai Admin

Elsewhere, set `BootstrapAdmin:Email`, `BootstrapAdmin:Password` and `BootstrapAdmin:TotpSecret` (a base32 key for the authenticator app) through user secrets or environment variables. They are used only while there is no Khaidai Admin at all, so remove them once the first Khaidai Admin has signed in. That Khaidai Admin adds the others in the back office, and each new Khaidai Admin sets up their own password and authenticator from a one-time link.

### Database roles

Migrations run as the connection string's user, which owns the tables. The app itself works as the `khaidai_app` role, which the migrations create; Postgres row-level security keeps that role to one Restaurant's rows at a time (ADR 0002). The connection's user must be able to switch to `khaidai_app`: a superuser can, and the migrations grant it to whoever runs them (which needs the `CREATEROLE` right).

The app switches role with `SET ROLE` on every connection it opens, so SQL running as the app could switch back. In production, give the app a login role of its own that doesn't own the tables (a member of `khaidai_app`), and keep the owner's credentials for migrations only. Because the role and the Restaurant are set per session, a pooler between the app and Postgres must not share sessions between clients: PgBouncer's transaction pooling would break isolation; session pooling is fine.

## Tests

```sh
dotnet test backend           # API tests against a Postgres container (Docker must be running)
cd web && npm run typecheck   # all TypeScript workspaces
cd web && npm run e2e         # Playwright smoke test (starts the apps; needs the local Postgres)
```
