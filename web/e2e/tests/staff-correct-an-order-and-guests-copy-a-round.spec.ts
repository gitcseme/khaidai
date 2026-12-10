import { expect, test, type Browser, type Page } from "@playwright/test";
import { joinTable, newTable } from "./table-code";
import { GUEST_APP, STAFF_APP } from "./apps";

const DISH = "Kacchi Biryani";
const KITCHEN_PHONE = "01700000007";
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

test("the Kitchen Voids an item, a Manager sends a Round for the Table, and the Guest copies their Round", async ({
  browser,
}) => {
  // A fresh Table, so this run's Rounds are the only ones on it.
  const table = await newTable();

  // ---- A Guest sends a Round of two lines: one plain, one with a note ----
  const guest = await (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
  await guest.goto(`${GUEST_APP}/t/${table.key}`);
  await joinTable(guest, table.key);
  await guest.getByRole("button", { name: `Add ${DISH}`, exact: true }).first().click();
  await guest.getByTestId("menu-item").filter({ hasText: DISH }).first().locator("button.open").click();
  await guest.getByLabel("Note for the kitchen").fill("less oil");
  await guest.getByRole("button", { name: /Add to Cart/ }).click();
  await expect(guest.getByTestId("cart-line")).toHaveCount(2);
  await guest.getByRole("button", { name: /Send Round to kitchen · 2/ }).click();
  await expect(guest.getByText("Round sent · Waiting for kitchen")).toBeVisible();
  await guest.getByRole("tab", { name: /Order/ }).click();

  // ---- The Kitchen Voids the plain one, with a reason and the PIN again ----
  const kitchen = await staffSignedIn(browser, "/kitchen", KITCHEN_PHONE);
  const round = kitchen.getByTestId("kitchen-round").filter({ hasText: `Table ${table.label}` });
  const plain = round.getByTestId("sent-line").filter({ hasNotText: "less oil" });
  await plain.getByRole("button", { name: `Void ${DISH}` }).click();
  await plain.getByLabel("Reason").selectOption({ label: "Wrong item" });
  await plain.getByLabel("Your PIN").fill(PIN);
  await plain.getByRole("button", { name: `Void ${DISH}` }).click();
  await expect(plain).toContainText("Voided: Wrong item");

  // ---- Every phone sees it crossed out, removed by Staff, and is told ----
  await expect(guest.getByRole("status").filter({ hasText: `${DISH} was removed by Staff` })).toBeVisible();
  const guestRound = guest.getByTestId("order-round").first();
  const removed = guestRound.getByTestId("round-line").filter({ hasText: "removed by Staff" });
  await expect(removed).toHaveCount(1);
  await expect(removed.locator("s")).toHaveText(`1× ${DISH}`);

  // ---- A Manager sends a Round for a Guest without a phone; the Table sees it by Staff ----
  const manager = await staffSignedIn(browser, "/tables", MANAGER_PHONE);
  await manager.getByRole("link", { name: `Order at Table ${table.label}` }).click();
  await expect(manager.getByRole("heading", { name: `Table ${table.label}` })).toBeVisible();
  await manager.getByRole("button", { name: `Add ${DISH}`, exact: true }).first().click();
  await manager.getByRole("button", { name: /Send Round · 1/ }).click();
  await expect(manager.getByTestId("table-round")).toHaveCount(2);
  await expect(manager.getByTestId("table-round").nth(1)).toContainText("by Demo Manager (Staff)");

  await expect(guest.getByTestId("order-round")).toHaveCount(2);
  await expect(guest.getByTestId("order-round").nth(1)).toContainText("by Staff");

  // ---- The Guest copies their own Round: the Voided item is skipped, and they land on the Menu ----
  await guestRound.getByRole("button", { name: "Copy my picks to my Cart" }).click();
  await expect(guest.getByRole("tab", { name: /Menu/ })).toHaveAttribute("aria-selected", "true");
  await expect(guest.getByRole("status").filter({ hasText: `Not added: ${DISH} (removed by Staff).` })).toBeVisible();
  const cart = guest.getByTestId("cart-line");
  await expect(cart).toHaveCount(1);
  await expect(cart).toContainText("less oil");
});
