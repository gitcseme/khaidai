import { expect, type Browser, type Page } from "@playwright/test";
import { freshCode } from "./authenticator";
import { tableCode } from "./arrange";
import { GUEST_APP, STAFF_APP } from "./apps";

// ---- The demo Staff the API seeds at the demo Restaurant in Development (Api/Modules/DevSeed.cs) ----

export type DemoStaff = { name: string; phone: string };

export const MANAGER: DemoStaff = { name: "Demo Manager", phone: "01700000001" };
export const KITCHEN: DemoStaff = { name: "Demo Kitchen", phone: "01700000007" };
export const OWNER: DemoStaff = { name: "Demo Owner", phone: "01700000009" };

/** Every demo Staff member's PIN. */
export const PIN = "1234";

// ---- Devices ----

/**
 * A Guest's phone of its own: a budget Android at 360 px. The budget-android project already gives every new context
 * this viewport; it is spelled out here, once, so a Guest's phone stays one whatever the project.
 */
export async function newPhone(browser: Browser): Promise<Page> {
  return (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
}

/** A Staff device on a counter screen's width: a tablet or a laptop at the counter, or the Kitchen's wall tablet. */
export async function counterScreen(browser: Browser): Promise<Page> {
  return (await browser.newContext({ viewport: { width: 1024, height: 768 } })).newPage();
}

// ---- Staff ----

/** A demo Staff member signs in with their phone number and PIN on this device, opening the Staff app at this path. */
export async function signIn(device: Page, path: string, staff: DemoStaff) {
  await device.goto(`${STAFF_APP}${path}`);
  await device.getByLabel("Phone number").fill(staff.phone);
  await device.getByLabel("PIN").fill(PIN);
  await device.getByRole("button", { name: "Sign in" }).click();
}

/** A counter screen of its own, open at this path with this demo Staff member signed in. */
export async function staffSignedIn(browser: Browser, path: string, staff: DemoStaff): Promise<Page> {
  const page = await counterScreen(browser);
  await signIn(page, path, staff);

  return page;
}

/** A new Staff member claims their account on this device: they choose a PIN and are signed in. */
export async function choosePinAndSignIn(device: Page, path: string, phone: string, pin = "4821") {
  await device.goto(`${STAFF_APP}${path}`);
  await device.getByRole("button", { name: "New here? Choose your PIN" }).click();
  await device.getByLabel("Phone number").fill(phone);
  await device.getByLabel("New 4-digit PIN").fill(pin);
  await device.getByRole("button", { name: "Save PIN and sign in" }).click();
}

// ---- Khaidai Admin ----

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
  const page = await counterScreen(browser);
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

// ---- Guests ----

/**
 * A Guest on the Table's page enters their name and the Table Code Staff told them, and the phone joins the Table.
 */
export async function joinTable(guest: Page, tableKey: string, name = "Asha") {
  await guest.getByLabel("Your name").fill(name);
  await guest.getByLabel("Table Code").fill(await tableCode(tableKey));
  await guest.getByRole("button", { name: "Join Table" }).click();
  await expect(guest.getByRole("button", { name: "Join Table" })).toHaveCount(0);
}

/** A Guest's phone of its own that has opened the Table's page and joined the Table under this display name. */
export async function guestPhone(browser: Browser, tableKey: string, name = "Asha"): Promise<Page> {
  const guest = await newPhone(browser);
  await guest.goto(`${GUEST_APP}/t/${tableKey}`);
  await joinTable(guest, tableKey, name);

  return guest;
}
