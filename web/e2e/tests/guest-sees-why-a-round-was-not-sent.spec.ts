import { expect, test } from "@playwright/test";
import { joinTable } from "./table-code";
import { GUEST_APP, STAFF_APP } from "./apps";

// The demo Manager the API seeds in Development, and the demo Restaurant's Table.
const MANAGER_PHONE = "01700000001";
const PIN = "1234";
const TABLE_URL = `${GUEST_APP}/t/demo-7`;

// No Round in this spec reaches the Kitchen: another spec counts the Kitchen's Rounds.
test("a Guest whose Cart has a Menu Item hidden meanwhile is told the kitchen can't take it, not to check the connection", async ({
  browser,
}) => {
  // The demo Restaurant's Menu stays between runs, so this run's names are its own.
  const run = Math.random().toString(36).slice(2, 7);
  const category = `Chotpoti ${run}`;
  const dish = `Doi Chotpoti ${run}`;

  const manager = await (await browser.newContext({ viewport: { width: 1024, height: 768 } })).newPage();
  await manager.goto(`${STAFF_APP}/menu`);
  await manager.getByLabel("Phone number").fill(MANAGER_PHONE);
  await manager.getByLabel("PIN").fill(PIN);
  await manager.getByRole("button", { name: "Sign in" }).click();
  await expect(manager.getByRole("heading", { name: "Menu", exact: true })).toBeVisible();

  await manager.getByLabel("Category name in English").fill(category);
  await manager.getByRole("button", { name: "Add Category" }).click();

  const panel = manager.getByTestId("category").filter({ hasText: category });
  await panel.getByRole("button", { name: `+ Add a Menu Item to ${category}` }).click();
  await panel.getByLabel("Name in English").fill(dish);
  await panel.getByLabel("Price (taka)").fill("80");
  await panel.getByRole("button", { name: "Add Menu Item" }).click();
  await expect(panel.getByTestId("editor-item")).toHaveCount(1);

  const guest = await (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
  await guest.goto(TABLE_URL);
  await joinTable(guest, "demo-7");
  await guest.getByRole("button", { name: `Add ${dish}` }).click();

  // While the dish is in the Guest's Cart, the Manager hides it.
  const item = panel.getByTestId("editor-item").filter({ hasText: dish });
  await item.getByRole("button", { name: "Edit" }).click();
  await panel.getByLabel("Hidden: Guests don't see it").check();
  await panel.getByRole("button", { name: "Save", exact: true }).click();
  await expect(item).toContainText("· Hidden");

  const send = guest.getByRole("button", { name: /Send Round to kitchen/ });
  await send.click();

  // Next.js keeps an empty route announcer with role=alert on every page; ours is the one that says "Not sent".
  const alert = guest.getByRole("alert").filter({ hasText: "Not sent" });
  await expect(alert).toContainText("can't take something in your Cart");
  await expect(guest.getByText("Check your connection")).toHaveCount(0);
  await expect(guest.getByRole("button", { name: "Retry" })).toHaveCount(0);
  await expect(send).toBeVisible();

  // Changing the Cart clears the alert.
  await guest.getByRole("button", { name: `Remove one ${dish}` }).click();
  await expect(alert).toHaveCount(0);
});
