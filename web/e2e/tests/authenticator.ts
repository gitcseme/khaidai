import { createHash, createHmac } from "node:crypto";
import { closeSync, openSync } from "node:fs";
import { tmpdir } from "node:os";
import path from "node:path";

const STEP_SECONDS = 30;
const BASE32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

/**
 * An authenticator app's code (RFC 6238: HMAC-SHA1, 6 digits, 30-second steps) from a period no run has
 * used yet: it waits for a later period to begin, because Khaidai accepts each code once only. Specs signing in
 * at once, in other workers too, each claim a period of their own.
 */
export async function freshCode(base32Secret: string): Promise<string> {
  const now = Date.now() / 1000;
  const step = claimStep(base32Secret, Math.floor(now / STEP_SECONDS) + 1);

  await new Promise((resolve) => setTimeout(resolve, (step * STEP_SECONDS - now) * 1000 + 200));

  return code(base32Secret, step);
}

/**
 * The first period from `from` that no other sign-in has claimed. A claim is a file only one process can create;
 * periods never come back, so old claims can stay.
 */
function claimStep(base32Secret: string, from: number): number {
  const secret = createHash("sha256").update(base32Secret).digest("hex").slice(0, 12);
  for (let step = from; ; step++) {
    try {
      closeSync(openSync(path.join(tmpdir(), `khaidai-e2e-totp-${secret}-${step}`), "wx"));
      return step;
    } catch (e) {
      if ((e as NodeJS.ErrnoException).code !== "EEXIST") {
        throw e;
      }
    }
  }
}

function code(base32Secret: string, step: number): string {
  const counter = Buffer.alloc(8);
  counter.writeBigUInt64BE(BigInt(step));

  const hash = createHmac("sha1", decodeBase32(base32Secret)).update(counter).digest();
  const offset = hash[hash.length - 1] & 0x0f;
  const binary = hash.readUInt32BE(offset) & 0x7fffffff;

  return String(binary % 1_000_000).padStart(6, "0");
}

function decodeBase32(text: string): Buffer {
  const bytes: number[] = [];
  let buffer = 0;
  let bits = 0;

  for (const c of text.replace(/=+$/, "").toUpperCase()) {
    buffer = (buffer << 5) | BASE32.indexOf(c);
    bits += 5;

    if (bits >= 8) {
      bytes.push((buffer >> (bits - 8)) & 0xff);
      bits -= 8;
    }
  }

  return Buffer.from(bytes);
}
