# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

Khaidai is a multi-tenant SaaS: Guests scan a Table's QR code, browse the Menu and send Rounds to the Kitchen; Staff run the Restaurant from one web app. The MVP spec is `.scratch/mvp/spec.md`; build tickets are GitHub issues. Use the domain words from `GLOSSARY.md` (Restaurant, Round, Order, Khaidai Admin…) in code, tests and UI, and avoid the synonyms it lists.

## Commands

Needs the .NET 10 SDK, Node 24 and Docker. See `README.md` for the demo logins.

```sh
docker compose up -d postgres                                      # local database
dotnet run --project backend/src/Khaidai.Api --launch-profile http # API on :5080; migrates and seeds a demo Restaurant in Development
dotnet run --project backend/src/Khaidai.Worker                    # worker: scheduled jobs, photo and video processing; start the API first, it migrates
cd web && npm install && npm run dev:guest                         # Guest app on :3000 (http://localhost:3000/t/demo-7)
cd web && npm run dev:staff                                        # Staff app on :5173

dotnet test backend                                                # API tests; each run starts its own Postgres container (Docker must be running)
dotnet test backend --filter "FullyQualifiedName~MenuEditorTests"  # one test class
cd web && npm run typecheck                                        # all TypeScript workspaces
cd web && npm run e2e                                              # Playwright; starts API + both apps, needs the local Postgres
cd web/e2e && npx playwright test tests/round-reaches-kitchen.spec.ts  # one e2e spec

dotnet tool restore                                                # dotnet-ef, pinned in backend/dotnet-tools.json
dotnet ef migrations add <Name> --project backend/src/Khaidai.Core # migrations live in Khaidai.Core/Data/Migrations (DesignTimeDbFactory)
```

## Architecture

- **Backend (`backend/`)** is an ASP.NET Core modular monolith.
  - `Khaidai.Core` holds the domain and the data layer, one folder per module (`Tenancy`, `Staff`, `Admin`, `Menu`, `Ordering`, `Billing`, `Planning`) plus the EF Core `Data` folder and `Sessions`: the session token, server-session and lockout-counter plumbing that Staff and Khaidai Admin sign-in share, each keeping its own limits and rules (ADR 0004). Both the API and the worker host it through `AddKhaidaiCore`.
  - `Core/Media` is plumbing too, because hosting is undecided: `IMediaStore` keeps uploads (`LocalMediaStore`, a folder: `<repo>/.media` in Development, a temp folder in tests), and `IMediaUrls` gives their CDN-style URLs, which the API serves under `/media` for now. What a module keeps there and which sizes it makes stay in the module, such as `Menu/MenuItemPhoto`.
  - `Khaidai.Api/Modules/*Endpoints.cs` are minimal-API endpoint groups. They keep their request/response records next to them and call into the Core services. Keep constants and enums inside their module; there is no shared kernel.
  - A Core service that can say no returns `Outcome<T>`: done, or a `Refusal` of some kind with its message, which lives next to its rule in the module (`Core/Outcome.cs` is plumbing only). Endpoints answer with `.Answer(...)`; `Api/Modules/Answers.cs` is the one place that maps a refusal's kind to an HTTP status and ProblemDetails.
  - `Khaidai.Worker` runs the scheduled jobs and media processing on Hangfire: one recurring job per `IScheduledJob` that Core registers. Each job lives in its module. The worker has no live hub, so its jobs reach Manager screens through a Postgres channel that the API's `AlertRelay` listens on.
- **Tenant isolation (ADR 0002)** has two layers:
  - Rows that implement `IRestaurantOwned` get an EF Core query filter.
  - Postgres row-level security also applies. `RestaurantScopeInterceptor` runs `SET ROLE khaidai_app` and sets `khaidai.restaurant_id` on every connection.
  - A unit of work is scoped once, or it sees no rows at all. In a request, the route groups in `Api/Modules/RestaurantScope.cs` decide the Restaurant (Table key, Staff session, or the back office URL's slug); put every endpoint on Restaurant-owned rows in one of them. Core services only read `db.RestaurantId`, which throws while unscoped; scoping again to another Restaurant throws too. Auth handlers resume sessions in a unit of work of their own (`IDbContextFactory<KhaidaiDb>`).
  - Migrations run as the table owner and create the role and the policies. A new Restaurant-owned table calls `migrationBuilder.IsolateRestaurantRows("Table")` (`Core/Data/RestaurantIsolation.cs`) in its migration; `RestaurantOwnedTablesTests` fails until it does.
- **Auth.** Staff and Khaidai Admin use separate authentication schemes.
  - Staff sign in with phone + PIN from any device (ADR 0004).
  - There is one authorization policy per `StaffPermission`, mapped to Roles in `StaffPermissions`, plus a step-up policy for sensitive actions.
  - Khaidai Admin signs in with password + TOTP.
- **Live updates** follow "push a hint, reload the state". The SignalR `LiveHub` only tells screens that something changed; they reload over HTTP, and also reload on every reconnect.
  - A Core service reports what happened by calling `IHappenings.Tell(...)` (`Core/Happenings.cs`) after it commits, never on a refusal; the happening records live in their module. `Api/Modules/LiveHints.cs` is the one place that maps a happening to hub groups. Endpoints don't send hints.
  - On the client, screens use `useLive(watched, reload)` over api-client's `watchLive` (`web/api-client/src/live.ts`), which owns the hub method names, reconnect-then-reload and the offline signal.
- **Frontends (`web/`, npm workspaces; ADR 0003)**:
  - `guest` is Next.js, server-rendered for SEO and for budget phones. It's a new Next.js version: read `web/guest/AGENTS.md` before touching it.
  - `staff` is a Vite React SPA covering Kitchen, Menu editor, Team and the Khaidai Admin back office.
  - `api-client` is the one hand-written TypeScript client both apps share. Money is always in poisha (1 taka = 100 poisha), and Menu text is `Bilingual` (en/bn).
  - The e2e tests run on a 360 px "budget-android" viewport. They take the apps' URLs from `web/e2e/tests/apps.ts` (`GUEST_APP`, `STAFF_APP`, `API`), never a hard-coded `localhost` port, because a worktree's `.env.local` can move every app to other ports (README, "Run a second checkout side by side").
- **Tests.** API tests host the whole backend in-process with `WebApplicationFactory` against a real Postgres container, using a `FakeTimeProvider` clock (`Harness/KhaidaiApp.cs`).
  - Tests act only through the public HTTP API and the hub, using actor helpers (`GuestPhone`, `StaffDevice`, `SignedInStaff`, `Arrange`).
  - Don't query the database to assert. The one sanctioned database read is `app.Schema` (`Harness/Schema.cs`), which checks the schema's tenant isolation, never a test's data.

## Agent skills

### Issue tracker

Issues are tracked in GitHub Issues (gitcseme/khaidai) via the `gh` CLI; older decision records stay under `.scratch/`. See `docs/agents/issue-tracker.md`.

### Triage labels

Default vocabulary: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: one `GLOSSARY.md` and `docs/adr/` at the repo root. See `docs/agents/domain.md`.

## Git flow

- **Branches:** create every branch from an up-to-date `develop`, never from `master`.
- **Branch name:** `khaidai#<ticket-number>-<title>`, where the ticket number is the GitHub issue number and the title is the issue title in lowercase with hyphens instead of spaces (git doesn't allow spaces), e.g. `khaidai#1-walking-skeleton-one-round-reaches-the-kitchen`.
- **Pull requests:** target `develop`.
