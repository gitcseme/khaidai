import { expect, test, type Browser, type Page } from "@playwright/test";
import { joinTable, newTable } from "./table-code";
import { GUEST_APP, STAFF_APP } from "./apps";

const MANAGER_PHONE = "01700000001"; // "Demo Manager"
const PIN = "1234";

async function staffSignedIn(browser: Browser, path: string, phone: string): Promise<Page> {
  const page = await (await browser.newContext({ viewport: { width: 1024, height: 768 } })).newPage();
  await page.goto(`${STAFF_APP}${path}`);
  await page.getByLabel("Phone number").fill(phone);
  await page.getByLabel("PIN").fill(PIN);
  await page.getByRole("button", { name: "Sign in" }).click();

  return page;
}

async function guestPhone(browser: Browser, tableKey: string, name: string): Promise<Page> {
  const guest = await (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
  await guest.goto(`${GUEST_APP}/t/${tableKey}`);
  await joinTable(guest, tableKey, name);

  return guest;
}

test("a Guest calls a waiter with one tap, the Table rings for Staff, and Going tells every phone", async ({ browser }) => {
  const manager = await staffSignedIn(browser, "/tables", MANAGER_PHONE);
  await expect(manager.getByRole("heading", { name: "Tables" })).toBeVisible();

  const table = await newTable();
  const asha = await guestPhone(browser, table.key, "Asha");
  const rafi = await guestPhone(browser, table.key, "Rafi");

  // ---- One tap on the bell in the header: every phone sees who called, and only the caller can cancel ----
  await asha.getByRole("button", { name: "Call Waiter" }).click();
  await expect(rafi.getByRole("status").filter({ hasText: "Waiter called by Asha" })).toBeVisible();
  await expect(asha.getByRole("status").filter({ hasText: "Waiter called by Asha" })).toBeVisible();
  await expect(asha.getByRole("button", { name: "Cancel call" })).toBeVisible();
  await expect(rafi.getByRole("button", { name: "Cancel call" })).toHaveCount(0);

  // The bell is on every tab.
  await rafi.getByRole("tab", { name: /Bill/ }).click();
  await expect(rafi.getByRole("button", { name: "Call Waiter" })).toBeVisible();

  // ---- The Table lights up with a bell on the Tables screen until someone taps Going ----
  const row = manager.getByTestId("table").filter({ hasText: `Table ${table.label}` });
  await expect(row).toContainText("Waiter called by Asha");
  await row.getByRole("button", { name: `Going to Table ${table.label}` }).click();
  await expect(row).toContainText("Demo Manager is going");

  // ---- Every phone sees a waiter is coming, with no Staff name ----
  for (const phone of [asha, rafi]) {
    await expect(phone.getByRole("status").filter({ hasText: "A waiter is coming" })).toBeVisible();
  }
  await expect(asha.getByText("Demo Manager")).toHaveCount(0);
});
