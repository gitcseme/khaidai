// Runs `next dev` or `next start` on this checkout's Guest port, pointed at its API (see ../local-checkout.mjs).
import { spawn } from "node:child_process";
import { createRequire } from "node:module";
import { apiUrl, guestPort } from "../local-checkout.mjs";

const next = createRequire(import.meta.url).resolve("next/dist/bin/next");
const command = process.argv[2] ?? "dev";

const child = spawn(process.execPath, [next, command, "-p", String(guestPort)], {
  stdio: "inherit",
  env: { ...process.env, KHAIDAI_API_URL: apiUrl },
});
child.on("exit", (code) => process.exit(code ?? 1));
