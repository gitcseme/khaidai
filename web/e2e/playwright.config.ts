import { defineConfig, devices } from "@playwright/test";
import { apiUrl, guestUrl, staffUrl } from "../local-checkout.mjs";

// Needs the local Postgres from docker-compose.yml (`docker compose up -d postgres`).
// The API seeds a demo Restaurant in Development: Guest URL /t/demo-7, Kitchen /kitchen
// (signed in as the demo Kitchen Staff member, phone 01700000007, PIN 1234).
// The apps run on the usual ports, or on the ones the repo's .env.local sets (see README).
export default defineConfig({
  testDir: "tests",
  timeout: 60_000,
  use: { trace: "retain-on-failure" },

  projects: [
    {
      name: "budget-android",
      use: { ...devices["Galaxy S9+"], viewport: { width: 360, height: 740 } },
    },
  ],

  webServer: [
    {
      command: "dotnet run --project ../../backend/src/Khaidai.Api --launch-profile http",
      url: `${apiUrl}/api/device`,
      reuseExistingServer: true,
      timeout: 180_000,
    },
    {
      // The worker runs the scheduled jobs (Hangfire), such as raising Rounds the Kitchen hasn't Accepted in time.
      command: "dotnet run --project ../../backend/src/Khaidai.Worker",
      wait: { stdout: /Starting Hangfire Server/ },
      timeout: 180_000,
    },
    {
      command: "npm run dev -w guest",
      cwd: "..",
      url: `${guestUrl}/t/demo-7`,
      reuseExistingServer: true,
      timeout: 180_000,
    },
    {
      command: "npm run dev -w staff",
      cwd: "..",
      url: `${staffUrl}/kitchen`,
      reuseExistingServer: true,
      timeout: 120_000,
    },
  ],
});
