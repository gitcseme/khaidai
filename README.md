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
cd web && npm install && npm run dev:guest                        # Guest app on :3000 → http://localhost:3000/t/demo-7
cd web && npm run dev:staff                                       # Staff app on :5173 → http://localhost:5173/kitchen (demo Kitchen: 01700000007, PIN 1234)
```

## Tests

```sh
dotnet test backend           # API tests against a Postgres container (Docker must be running)
cd web && npm run typecheck   # all TypeScript workspaces
cd web && npm run e2e         # Playwright smoke test (starts the apps; needs the local Postgres)
```
