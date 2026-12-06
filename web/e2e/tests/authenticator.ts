import { createHmac } from "node:crypto";

const STEP_SECONDS = 30;
const BASE32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

/**
 * An authenticator app's code (RFC 6238: HMAC-SHA1, 6 digits, 30-second steps) from a period no run has
 * used yet: it waits for the next period to begin, because Khaidai accepts each code once only.
 */
export async function freshCode(base32Secret: string): Promise<string> {
  const now = Date.now() / 1000;
  const nextStep = Math.floor(now / STEP_SECONDS) + 1;

  await new Promise((resolve) => setTimeout(resolve, (nextStep * STEP_SECONDS - now) * 1000 + 200));

  return code(base32Secret, nextStep);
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
