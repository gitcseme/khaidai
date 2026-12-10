import { expect, test, type Browser, type Page } from "@playwright/test";
import { joinTable, newTable } from "./table-code";
import { GUEST_APP, STAFF_APP } from "./apps";

const DISH = "Kacchi Biryani"; // ৳420 at the demo Restaurant
const MANAGER_PHONE = "01700000001";
const PIN = "1234";

async function managerSignedIn(browser: Browser): Promise<Page> {
  const page = await (await browser.newContext({ viewport: { width: 1024, height: 768 } })).newPage();
  await page.goto(`${STAFF_APP}/tables`);
  await page.getByLabel("Phone number").fill(MANAGER_PHONE);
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

test("a Manager discounts the Bill, removes a stranger's phone, moves the Order and Clears the Table", async ({ browser }) => {
  // ---- Asha orders at one Table; a stranger has the code too ----
  const table = await newTable();
  const patio = await newTable();
  const asha = await guestPhone(browser, table.key, "Asha");
  await asha.getByRole("button", { name: `Add ${DISH}`, exact: true }).first().click();
  await asha.getByRole("button", { name: /Send Round to kitchen · 1/ }).click();
  await expect(asha.getByText("Round sent · Waiting for kitchen")).toBeVisible();
  const stranger = await guestPhone(browser, table.key, "Stranger");

  const manager = await managerSignedIn(browser);
  await manager.getByRole("link", { name: `Order at Table ${table.label}` }).click();
  const actions = manager.getByRole("region", { name: "Table actions" });

  // ---- A Tk 100 Discount, with a reason and the PIN again: every phone's Bill shows it ----
  await actions.getByRole("button", { name: "Discount", exact: true }).click();
  await actions.getByLabel("Fixed amount").check();
  await actions.getByLabel("Discount (Tk)").fill("100");
  await actions.getByLabel("Reason").fill("Birthday");
  await actions.getByLabel("Your PIN").fill(PIN);
  await actions.getByRole("button", { name: "Apply Discount" }).click();
  await expect(actions.getByText("Discount applied.")).toBeVisible();
  await expect(manager.getByTestId("bill-discount")).toHaveText("Discount −৳100 · Birthday");

  await asha.getByRole("tab", { name: /Bill/ }).click();
  await expect(asha.getByTestId("bill-sum").filter({ hasText: "Discount" })).toHaveText("Discount−৳100");

  // ---- The stranger's phone is removed: it can't order to the Table any more ----
  await actions.getByRole("button", { name: "Remove Stranger's phone" }).click();
  await actions.getByLabel("Reason").fill("Not seated here");
  await actions.getByLabel("Your PIN").fill(PIN);
  await actions.getByRole("button", { name: "Remove Stranger's phone" }).click();
  await expect(actions.getByTestId("joined-phone")).toHaveText([/Asha/]);
  await expect(stranger.getByText("Staff removed this phone from the Table's Order.", { exact: false })).toBeVisible();
  await expect(stranger.getByRole("button", { name: /Send Round/ })).toHaveCount(0);

  // ---- The group changes seats: the Order moves to the patio, and Asha's phone follows it ----
  await actions.getByRole("button", { name: "Move to another Table" }).click();
  await actions.getByLabel("Move to").selectOption({ label: `Table ${patio.label}` });
  await actions.getByRole("button", { name: "Move Order" }).click();
  await expect(manager.getByRole("heading", { name: `Table ${patio.label}` })).toBeVisible();
  await expect(manager.getByTestId("table-round")).toHaveCount(1);

  await expect(asha).toHaveURL(new RegExp(`/t/${patio.key}$`));
  await expect(asha.getByText(`Table ${patio.label}`)).toBeVisible();
  await asha.getByRole("tab", { name: /Order/ }).click();
  await expect(asha.getByText("Round 1")).toBeVisible();

  // ---- A walk-out: the Manager Clears the patio Table, and the phone needs the new Table Code ----
  await manager.getByRole("region", { name: "Table actions" }).getByRole("button", { name: "Clear Table" }).click();
  const clearing = manager.getByRole("region", { name: "Table actions" });
  await clearing.getByLabel("Reason").fill("Walk-out");
  await clearing.getByLabel("Your PIN").fill(PIN);
  await clearing.getByRole("button", { name: `Clear Table ${patio.label}` }).click();
  await expect(clearing.getByText(`Table ${patio.label} cleared. It has a new Table Code.`)).toBeVisible();
  await expect(manager.getByText("Nothing sent yet.")).toBeVisible();

  await expect(asha.getByRole("button", { name: "Join Table" })).toBeVisible();
});
