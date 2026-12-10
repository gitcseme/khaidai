import type { Browser, Page } from "@playwright/test";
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

/** A Guest's phone of its own that has joined the Table under this display name. */
export async function guestPhone(browser: Browser, tableKey: string, name: string): Promise<Page> {
  const guest = await (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
  await guest.goto(`${GUEST_APP}/t/${tableKey}`);
  await joinTable(guest, tableKey, name);

  return guest;
}
