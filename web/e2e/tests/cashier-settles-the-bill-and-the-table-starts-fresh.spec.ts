import { expect, test, type Browser, type Page } from "@playwright/test";
import { joinTable, newTable, tableCode } from "./table-code";
import { GUEST_APP, STAFF_APP } from "./apps";

const DISH = "Kacchi Biryani"; // ৳420 at the demo Restaurant
// The demo Manager records Payments as a Cashier would.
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

test("the Cashier takes cash and card, every phone keeps the paid Bill, and the Table starts fresh", async ({ browser }) => {
  // ---- VAT 15% on top of the prices and a 10% service charge, with the Restaurant's BIN ----
  const cashier = await staffSignedIn(browser, "/settings", MANAGER_PHONE);
  await cashier.getByLabel("VAT rate").selectOption({ label: "15%" });
  await cashier.getByLabel(/Menu prices include VAT/).setChecked(false);
  await cashier.getByLabel(/Service charge/).fill("10");
  await cashier.getByLabel(/Restaurant BIN/).fill("0001234560101");
  await cashier.getByRole("button", { name: "Save Bill settings" }).click();
  await expect(cashier.getByText("Bill settings saved")).toBeVisible();

  // ---- Two Guests at a fresh Table; one sends a Round ----
  const table = await newTable();
  const oldCode = await tableCode(table.key);
  const asha = await guestPhone(browser, table.key, "Asha");
  const rafi = await guestPhone(browser, table.key, "Rafi");
  await asha.getByRole("button", { name: `Add ${DISH}`, exact: true }).first().click();
  await asha.getByRole("button", { name: /Send Round to kitchen · 1/ }).click();
  await expect(asha.getByText("Round sent · Waiting for kitchen")).toBeVisible();

  // ---- The Cashier opens the Table: 420 + 42 service charge + 69.30 VAT = 531.30, rounded down to 531 ----
  await cashier.getByRole("link", { name: "Tables" }).click();
  await cashier.getByRole("link", { name: `Order at Table ${table.label}` }).click();
  const settle = cashier.getByRole("region", { name: "Bill and Payments" });
  await expect(settle.getByTestId("bill-owed")).toHaveText("Total ৳531 · paid ৳0 · owed ৳531");

  // Part in cash…
  await settle.getByLabel("Amount (Tk)").fill("300");
  await settle.getByRole("button", { name: "Record Payment" }).click();
  await expect(settle.getByTestId("bill-owed")).toHaveText("Total ৳531 · paid ৳300 · owed ৳231");
  await expect(settle.getByTestId("payment")).toHaveCount(1);

  // …the rest by card, with the VAT challan number: the Bill is paid and gets its number.
  await settle.getByLabel("Card").check();
  await expect(settle.getByLabel("Amount (Tk)")).toHaveValue("231");
  await settle.getByLabel("VAT challan number (optional)").fill("VC-118");
  await settle.getByRole("button", { name: "Record Payment" }).click();
  const paid = settle.getByRole("status").filter({ hasText: /Bill No\. \d+ paid/ });
  await expect(paid).toBeVisible();
  const billNumber = (await paid.textContent())!.match(/Bill No\. (\d+)/)![1];

  // ---- Every phone shows the paid Bill read-only; nothing can be ordered from it ----
  for (const phone of [asha, rafi]) {
    await expect(phone.getByText("Paid, thank you")).toBeVisible();
    await expect(phone.getByRole("heading", { name: `Bill No. ${billNumber}` })).toBeVisible();
    await expect(phone.getByText(/BIN 0001234560101/)).toBeVisible();
    await expect(phone.getByText(/VAT challan VC-118/)).toBeVisible();
    await expect(phone.getByTestId("bill-sum").last()).toHaveText("Total৳531");
    await expect(phone.getByTestId("bill-payment")).toHaveText(["Cash৳300", "Card৳231"]);
    await expect(phone.getByRole("button", { name: /Send Round/ })).toHaveCount(0);
    await expect(phone.getByRole("tab")).toHaveCount(0);
    await expect(phone.locator("body")).not.toContainText(/Mushak/i);
  }

  // ---- The Table has a new Table Code; a new scan asks for it and starts a fresh Order ----
  const newCode = await tableCode(table.key);
  expect(newCode).not.toBe(oldCode);

  await asha.reload();
  await joinTable(asha, table.key, "Asha");
  await asha.getByRole("tab", { name: /Bill/ }).click();
  await expect(asha.getByText("The Bill will show here as your Table orders.")).toBeVisible();
});
