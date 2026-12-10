import { expect, test, type Browser, type Page } from "@playwright/test";
import { joinTable, newTable } from "./table-code";
import { GUEST_APP, STAFF_APP } from "./apps";

const DISH = "Kacchi Biryani"; // ৳420 at the demo Restaurant
const MANAGER_PHONE = "01700000001";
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

async function sendOne(guest: Page) {
  await guest.getByRole("tab", { name: /Menu/ }).click();
  await guest.getByRole("button", { name: `Add ${DISH}`, exact: true }).first().click();
  await guest.getByRole("button", { name: /Send Round to kitchen · 1/ }).click();
  await expect(guest.getByText("Round sent · Waiting for kitchen")).toBeVisible();
}

test("every phone sees the same Bill, any phone asks for it, and the Table lights up for Staff", async ({ browser }) => {
  // ---- A Manager sets VAT at 15% on top of the prices, and a 10% service charge ----
  const manager = await staffSignedIn(browser, "/settings", MANAGER_PHONE);
  await manager.getByLabel("VAT rate").selectOption({ label: "15%" });
  await manager.getByLabel(/Menu prices include VAT/).setChecked(false);
  await manager.getByLabel(/Service charge/).fill("10");
  await manager.getByRole("button", { name: "Save Bill settings" }).click();
  await expect(manager.getByText("Bill settings saved")).toBeVisible();
  await manager.getByRole("link", { name: "Tables" }).click();

  // ---- A Guest sends a Round; both phones at the Table see the Bill ----
  const table = await newTable();
  const asha = await guestPhone(browser, table.key, "Asha");
  const rafi = await guestPhone(browser, table.key, "Rafi");
  await sendOne(asha);

  for (const phone of [asha, rafi]) {
    await phone.getByRole("tab", { name: /Bill/ }).click();
    await expect(phone.getByTestId("bill-line")).toHaveText([`1× ${DISH}৳420`]);
    // 420 + 42 service charge = 462; VAT 15% = 69.30; 531.30 rounded down to whole taka.
    await expect(phone.getByTestId("bill-sum")).toHaveText([
      "Subtotal৳420",
      "Service charge 10%৳42",
      "VAT 15%৳69.30",
      "Rounding−৳0.30",
      "Total৳531",
    ]);
  }

  // ---- Asha asks for the Bill: every phone shows Staff are coming, and the Table lights up for the Manager ----
  await asha.getByRole("button", { name: "Ask for the Bill" }).click();
  await expect(rafi.getByRole("status").filter({ hasText: "Staff are coming with your Bill" })).toBeVisible();
  await expect(asha.getByRole("status").filter({ hasText: "Staff are coming with your Bill" })).toBeVisible();

  const row = manager.getByTestId("table").filter({ hasText: `Table ${table.label}` });
  await expect(row).toContainText("Bill requested");

  // ---- A late coffee is still possible: Rounds can still be sent, and the Bill grows ----
  await sendOne(rafi);
  await rafi.getByRole("tab", { name: /Bill/ }).click();
  await expect(rafi.getByTestId("bill-line")).toHaveCount(2);
  await expect(rafi.getByTestId("bill-sum").last()).toHaveText("Total৳1,062");
});
