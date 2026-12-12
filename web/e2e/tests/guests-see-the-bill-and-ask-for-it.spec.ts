import { expect, test, type Page } from "@playwright/test";
import { newTable } from "./arrange";
import { guestPhone, MANAGER, staffSignedIn } from "./people";

const DISH = "Kacchi Biryani"; // ৳420 at the demo Restaurant

async function sendOne(guest: Page) {
  await guest.getByRole("tab", { name: /Menu/ }).click();
  await guest.getByRole("button", { name: `Add ${DISH}`, exact: true }).first().click();
  await guest.getByRole("button", { name: /Send Round to kitchen · 1/ }).click();
  await expect(guest.getByText("Round sent · Waiting for kitchen")).toBeVisible();
}

test("every phone sees the same Bill, any phone asks for it, and the Table lights up for Staff", async ({ browser }) => {
  // ---- A Manager sets VAT at 15% on top of the prices, and a 10% service charge ----
  const manager = await staffSignedIn(browser, "/settings", MANAGER);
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
