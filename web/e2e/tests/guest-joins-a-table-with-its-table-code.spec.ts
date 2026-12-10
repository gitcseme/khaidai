import { expect, test, type Browser, type Page } from "@playwright/test";
import { GUEST_APP, STAFF_APP } from "./apps";

// The demo Manager and Kitchen Staff member the API seeds in Development.
const MANAGER_PHONE = "01700000001";
const KITCHEN_PHONE = "01700000007";
const PIN = "1234";

async function signedIn(browser: Browser, phone: string, path: string): Promise<Page> {
  const page = await (await browser.newContext({ viewport: { width: 1024, height: 768 } })).newPage();
  await page.goto(`${STAFF_APP}${path}`);
  await page.getByLabel("Phone number").fill(phone);
  await page.getByLabel("PIN").fill(PIN);
  await page.getByRole("button", { name: "Sign in" }).click();

  return page;
}

/** A Table label of this run's own, as other runs add Tables to the same demo Restaurant. */
const newLabel = (prefix: string) => `${prefix} ${Math.random().toString(36).slice(2, 7)}`;

/** A 4-digit code that isn't `code`. */
const wrongCode = (code: string) => String((Number(code) + 1) % 10_000).padStart(4, "0");

test("a Manager sets up a Table and prints its QR card; a Guest joins it with the Table Code and orders", async ({
  browser,
}) => {
  // ---- The Manager adds a Table and prints the QR cards ----
  const manager = await signedIn(browser, MANAGER_PHONE, "/tables");
  await expect(manager.getByRole("heading", { name: "Tables" })).toBeVisible();

  const label = newLabel("Patio");
  await manager.getByLabel("Table label").fill(label);
  await manager.getByRole("button", { name: "Add Table" }).click();
  const row = manager.getByTestId("table").filter({ hasText: `Table ${label}` });
  await expect(row).toBeVisible();

  const code = (await row.getByLabel(`Table Code for Table ${label}`).textContent())!.trim();
  expect(code).toMatch(/^\d{4}$/);
  const shortUrl = (await row.getByRole("link", { name: /^http/ }).textContent())!.trim();
  expect(shortUrl).toMatch(new RegExp(`^${GUEST_APP}/t/[a-z0-9]+$`));

  const download = manager.waitForEvent("download");
  await manager.getByRole("link", { name: "Print QR cards (PDF)" }).click();
  expect((await download).suggestedFilename()).toMatch(/qr-cards\.pdf$/);

  // ---- Kitchen reads the same Table Code, to tell the Guests ----
  const kitchen = await signedIn(browser, KITCHEN_PHONE, "/tables");
  await expect(kitchen.getByLabel(`Table Code for Table ${label}`)).toHaveText(code);
  await expect(kitchen.getByRole("button", { name: "Add Table" })).toHaveCount(0);

  // ---- The Guest scans the QR code: a wrong code says the tries left, the right one joins ----
  const guest = await (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
  await guest.goto(shortUrl);
  await expect(guest.getByText(`Table ${label}`)).toBeVisible();
  await expect(guest.getByText("Ask Staff for your Table's 4-digit code.")).toBeVisible();

  await guest.getByLabel("Your name").fill("Asha");
  await guest.getByLabel("Table Code").fill(wrongCode(code));
  await guest.getByRole("button", { name: "Join Table" }).click();
  await expect(guest.getByRole("alert").filter({ hasText: "Wrong code" })).toHaveText("Wrong code. 4 tries left.");

  await guest.getByLabel("Table Code").fill(code);
  await guest.getByRole("button", { name: "Join Table" }).click();
  await expect(guest.getByRole("button", { name: /Send Round to kitchen/ })).toBeVisible();

  // ---- After a refresh the phone is still joined, and its Round reaches the Kitchen ----
  await guest.reload();
  await guest.getByRole("button", { name: "Add Kacchi Biryani" }).first().click();
  await guest.getByRole("button", { name: /Send Round to kitchen · 1/ }).click();
  await expect(guest.getByText("Round sent · Waiting for kitchen")).toBeVisible();
  await expect(guest.getByLabel("Table Code")).toHaveCount(0);

  await kitchen.goto(`${STAFF_APP}/kitchen`);
  await expect(kitchen.getByTestId("kitchen-round").filter({ hasText: `Table ${label}` })).toContainText("Kacchi Biryani");
});

test("a deleted Table's QR code tells the Guest the table no longer exists", async ({ browser }) => {
  const manager = await signedIn(browser, MANAGER_PHONE, "/tables");
  const label = newLabel("Old");
  await manager.getByLabel("Table label").fill(label);
  await manager.getByRole("button", { name: "Add Table" }).click();
  const row = manager.getByTestId("table").filter({ hasText: `Table ${label}` });
  const shortUrl = (await row.getByRole("link", { name: /^http/ }).textContent())!.trim();

  await row.getByRole("button", { name: "Delete" }).click();
  await row.getByRole("button", { name: `Delete Table ${label}: its QR code stops working` }).click();
  await expect(row).toHaveCount(0);

  const guest = await (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
  await guest.goto(shortUrl);
  await expect(guest.getByRole("heading", { name: "This table no longer exists" })).toBeVisible();
});
