// Lets a second checkout of the repo (a git worktree) run beside the first, on its own ports. The optional,
// gitignored .env.local at the repo root sets KHAIDAI_API_PORT, KHAIDAI_GUEST_PORT and KHAIDAI_STAFF_PORT; the API
// and the worker read the same file. Without it, every app keeps its usual port.
import { existsSync } from "node:fs";
import { dirname, join } from "node:path";

// The repo root is the nearest folder with .git: a directory in the main checkout, a file in a worktree.
// Found from the working directory, because Playwright loads this file as CommonJS, without import.meta.
function localEnvFile() {
  for (let dir = process.cwd(); ; dir = dirname(dir)) {
    if (existsSync(join(dir, ".git"))) {
      return join(dir, ".env.local");
    }
    if (dirname(dir) === dir) {
      return undefined;
    }
  }
}

const file = localEnvFile();
if (file && existsSync(file)) {
  process.loadEnvFile(file);
}

const port = (name, fallback) => Number(process.env[name] ?? fallback);

export const apiPort = port("KHAIDAI_API_PORT", 5080);
export const guestPort = port("KHAIDAI_GUEST_PORT", 3000);
export const staffPort = port("KHAIDAI_STAFF_PORT", 5173);

export const apiUrl = process.env.KHAIDAI_API_URL ?? `http://localhost:${apiPort}`;
export const guestUrl = `http://localhost:${guestPort}`;
export const staffUrl = `http://localhost:${staffPort}`;
