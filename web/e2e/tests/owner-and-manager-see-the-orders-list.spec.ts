import { expect, test } from "@playwright/test";
import { guestPhone, staffSignedIn } from "./people";
import { newTable } from "./table-code";

const DISH = "Kacchi Biryani";
const MANAGER_PHONE = "01700000001";
const OWNER_PHONE = "01700000009";

// Other specs change the demo Restaurant's VAT and service charge as they run, so this one never checks an amount:
// only which Orders show, where, and that a row opens its Bill.
test("the Manager follows today's Orders and the Owner opens a paid Bill from the list", async ({ browser }) => {
  // ---- A Guest at a fresh Table sends a Round: the Order is in progress ----
  const table = await newTable();
  const asha = await guestPhone(browser, table.key, "Asha");
  await asha.getByRole("button", { name: `Add ${DISH}`, exact: true }).first().click();
  await asha.getByRole("button", { name: /Send Round to kitchen · 1/ }).click();
  await expect(asha.getByText("Round sent · Waiting for kitchen")).toBeVisible();

  const manager = await staffSignedIn(browser, "/tables", MANAGER_PHONE);
  await manager.getByRole("link", { name: "Orders" }).click();
  await expect(manager.getByRole("heading", { name: "Orders" })).toBeVisible();
  await expect(manager.getByTestId("orders-summary")).toContainText("Today ·");
  const ours = manager.getByTestId("order-row").filter({ hasText: `Table ${table.label} ·` });
  await expect(ours).toContainText("In progress");

  // A Manager follows today only: there is nothing to pick another day with.
  await expect(manager.getByRole("button", { name: "Yesterday" })).toHaveCount(0);

  // ---- The Manager settles the Bill at the counter ----
  await manager.getByRole("link", { name: "Tables" }).click();
  await manager.getByRole("link", { name: `Order at Table ${table.label}` }).click();
  const settle = manager.getByRole("region", { name: "Bill and Payments" });
  await settle.getByRole("button", { name: "Record Payment" }).click();
  const paid = settle.getByRole("status").filter({ hasText: /Bill No\. \d+ paid/ });
  await expect(paid).toBeVisible();
  const billNumber = (await paid.textContent())!.match(/Bill No\. (\d+)/)![1];

  // ---- On the list the Order is paid, by cash, under its Bill number ----
  await manager.getByRole("link", { name: "Orders" }).click();
  await expect(ours).toContainText(`Bill No. ${billNumber} · Table ${table.label} ·`);
  await expect(ours).toContainText("Cash");
  await expect(ours).not.toContainText("In progress");

  // ---- The Owner picks other days, comes back to today, and taps the Order to see its Bill ----
  const owner = await staffSignedIn(browser, "/orders", OWNER_PHONE);
  const ownersRow = owner.getByTestId("order-row").filter({ hasText: `Bill No. ${billNumber} ·` });
  await expect(ownersRow).toBeVisible();

  await owner.getByRole("button", { name: "Yesterday" }).click();
  await expect(owner.getByTestId("orders-summary")).toContainText("Yesterday ·");
  await expect(ownersRow).toHaveCount(0);

  // A range of days lists each day under its own heading, Bangladesh time.
  const today = new Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Dhaka" }).format(new Date());
  const yesterday = new Date(Date.parse(`${today}T00:00:00Z`) - 86_400_000).toISOString().slice(0, 10);
  await owner.getByLabel("From").fill(yesterday);
  await owner.getByLabel("To").fill(today);
  await owner.getByRole("button", { name: "Show" }).click();
  await expect(owner.getByTestId("orders-summary")).toContainText(`${yesterday} to ${today} ·`);
  await expect(owner.getByRole("region", { name: today }).getByTestId("order-row").filter({ hasText: `Bill No. ${billNumber} ·` })).toBeVisible();

  await owner.getByRole("button", { name: "Today" }).click();
  await expect(owner.getByTestId("orders-summary")).toContainText("Today ·");
  await ownersRow.getByRole("button").click();
  await expect(ownersRow.getByTestId("bill-line")).toContainText(`1× ${DISH}`);
  await expect(ownersRow.getByTestId("order-bill-total")).toContainText("Total ৳");
});
