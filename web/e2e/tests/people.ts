import type { Browser, Page } from "@playwright/test";
import { freshCode } from "./authenticator";
import { joinTable } from "./table-code";
import { GUEST_APP, STAFF_APP } from "./apps";

const PIN = "1234"; // every demo Staff member's PIN

/** A Staff device, on a counter screen's width, signed in as the demo Staff member with this phone number. */
export async function staffSignedIn(browser: Browser, path: string, phone: string): Promise<Page> {
  const page = await (await browser.newContext({ viewport: { width: 1024, height: 768 } })).newPage();
  await page.goto(`${STAFF_APP}${path}`);
  await page.getByLabel("Phone number").fill(phone);
  await page.getByLabel("PIN").fill(PIN);
  await page.getByRole("button", { name: "Sign in" }).click();

  return page;
}

// The first Khaidai Admin the API sets up in Development (appsettings.Development.json).
export const ADMIN_EMAIL = "admin@khaidai.local";
const ADMIN_PASSWORD = "khaidai demo admin";
const ADMIN_TOTP_SECRET = "JBSWY3DPEHPK3PXP";

/**
 * A back office device, on a counter screen's width, open at this path with the first Khaidai Admin signed in.
 * Waiting for a fresh authenticator code can take half a minute. Khaidai accepts each code once only, so when a
 * spec running alongside used the same code first, this one waits for the next.
 */
export async function adminSignedIn(browser: Browser, path: string): Promise<Page> {
  const page = await (await browser.newContext({ viewport: { width: 1024, height: 768 } })).newPage();
  await page.goto(`${STAFF_APP}${path}`);
  await page.getByLabel("Email").fill(ADMIN_EMAIL);
  await page.getByLabel("Password").fill(ADMIN_PASSWORD);

  const signedIn = page.getByText(`Khaidai Admin · ${ADMIN_EMAIL}`);
  const refused = page.getByRole("alert");
  for (let attempt = 1; ; attempt++) {
    await page.getByLabel("Code from your authenticator app").fill(await freshCode(ADMIN_TOTP_SECRET));
    await page.getByRole("button", { name: "Sign in" }).click();
    await signedIn.or(refused).first().waitFor();

    if ((await signedIn.isVisible()) || attempt === 3) {
      return page;
    }
  }
}

/** A Guest's phone of its own that has joined the Table under this display name. */
export async function guestPhone(browser: Browser, tableKey: string, name: string): Promise<Page> {
  const guest = await (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
  await guest.goto(`${GUEST_APP}/t/${tableKey}`);
  await joinTable(guest, tableKey, name);

  return guest;
}
