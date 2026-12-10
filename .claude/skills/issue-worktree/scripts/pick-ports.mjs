// Prints the .env.local lines for an issue's worktree: its own ports and its own database.
//
// Usage: node pick-ports.mjs <issue-number>
//
// The ports are stable per issue (API 7100+k, Guest 3100+k, Staff 5200+k, with k = issue % 100), so a worktree
// keeps its URLs. A port that is in use right now, or that another worktree's .env.local already claims, moves
// up by 100 until a free one turns up.
import { execFileSync } from "node:child_process";
import { existsSync, readdirSync, readFileSync } from "node:fs";
import { createServer } from "node:net";
import { dirname, join } from "node:path";

const issue = Number(process.argv[2]);
if (!Number.isInteger(issue) || issue <= 0) {
  console.error("Usage: node pick-ports.mjs <issue-number>");
  process.exit(2);
}

// The main checkout's root, also when this runs inside a worktree.
const commonDir = execFileSync("git", ["rev-parse", "--path-format=absolute", "--git-common-dir"], { encoding: "utf8" }).trim();
const worktrees = join(dirname(commonDir), ".claude", "worktrees");

// Ports other worktrees' .env.local files hold, except this issue's own worktree.
const claimed = new Set();
if (existsSync(worktrees)) {
  for (const name of readdirSync(worktrees)) {
    const file = join(worktrees, name, ".env.local");
    if (name === String(issue) || !existsSync(file)) continue;
    for (const match of readFileSync(file, "utf8").matchAll(/^KHAIDAI_\w+_PORT=(\d+)/gm)) {
      claimed.add(Number(match[1]));
    }
  }
}

const isFree = (port) =>
  new Promise((resolve) => {
    const server = createServer();
    server.once("error", () => resolve(false));
    server.listen(port, () => server.close(() => resolve(true)));
  });

async function pick(base) {
  for (let port = base + (issue % 100); port < base + 1000; port += 100) {
    if (!claimed.has(port) && (await isFree(port))) {
      claimed.add(port);
      return port;
    }
  }
  throw new Error(`No free port from ${base} to ${base + 999}.`);
}

console.log(`KHAIDAI_API_PORT=${await pick(7100)}`);
console.log(`KHAIDAI_GUEST_PORT=${await pick(3100)}`);
console.log(`KHAIDAI_STAFF_PORT=${await pick(5200)}`);
console.log(`KHAIDAI_DATABASE=khaidai_${issue}`);
