import { expect, test } from "@playwright/test";
import { newTable } from "./arrange";
import { guestPhone, KITCHEN, MANAGER, PIN, staffSignedIn } from "./people";

const DISH = "Kacchi Biryani";

test("the Kitchen Voids an item, a Manager sends a Round for the Table, and the Guest copies their Round", async ({
  browser,
}) => {
  // A fresh Table, so this run's Rounds are the only ones on it.
  const table = await newTable();

  // ---- A Guest sends a Round of two lines: one plain, one with a note ----
  const guest = await guestPhone(browser, table.key);
  await guest.getByRole("button", { name: `Add ${DISH}`, exact: true }).first().click();
  await guest.getByTestId("menu-item").filter({ hasText: DISH }).first().locator("button.open").click();
  await guest.getByLabel("Note for the kitchen").fill("less oil");
  await guest.getByRole("button", { name: /Add to Cart/ }).click();
  await expect(guest.getByTestId("cart-line")).toHaveCount(2);
  await guest.getByRole("button", { name: /Send Round to kitchen · 2/ }).click();
  await expect(guest.getByText("Round sent · Waiting for kitchen")).toBeVisible();
  await guest.getByRole("tab", { name: /Order/ }).click();

  // ---- The Kitchen Voids the plain one, with a reason and the PIN again ----
  const kitchen = await staffSignedIn(browser, "/kitchen", KITCHEN);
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
  const manager = await staffSignedIn(browser, "/tables", MANAGER);
  await manager.getByRole("link", { name: `Order at Table ${table.label}` }).click();
  await expect(manager.getByRole("heading", { name: `Table ${table.label}` })).toBeVisible();
  await manager.getByRole("button", { name: `Add ${DISH}`, exact: true }).first().click();
  await manager.getByRole("button", { name: /Send Round · 1/ }).click();
  await expect(manager.getByTestId("table-round")).toHaveCount(2);
  await expect(manager.getByTestId("table-round").nth(1)).toContainText(`by ${MANAGER.name} (Staff)`);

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
