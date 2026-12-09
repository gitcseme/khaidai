import { defineConfig, devices } from "@playwright/test";

// Needs the local Postgres from docker-compose.yml (`docker compose up -d postgres`).
// The API seeds a demo Restaurant in Development: Guest URL /t/demo-7, Kitchen /kitchen
// (signed in as the demo Kitchen Staff member, phone 01700000007, PIN 1234).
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
      url: "http://localhost:5080/api/device",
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
      url: "http://localhost:3000/t/demo-7",
      reuseExistingServer: true,
      timeout: 180_000,
    },
    {
      command: "npm run dev -w staff",
      cwd: "..",
      url: "http://localhost:5173/kitchen",
      reuseExistingServer: true,
      timeout: 120_000,
    },
  ],
});
