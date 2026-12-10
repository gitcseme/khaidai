import { expect, test } from "@playwright/test";
import { GUEST_APP, STAFF_APP } from "./apps";

// The demo Manager the API seeds in Development, and the demo Restaurant's Table.
const MANAGER_PHONE = "01700000001";
const PIN = "1234";
const TABLE_URL = `${GUEST_APP}/t/demo-7`;

test("a Manager adds a Category and Menu Items; a Guest at the Table sees them in English and Bangla", async ({
  browser,
}) => {
  // The demo Restaurant's Menu stays between runs, so this run's names are its own.
  const run = Math.random().toString(36).slice(2, 7);
  const category = `Fuchka ${run}`;
  const dish = `Doi Fuchka ${run}`;
  const hiddenDish = `Secret Fuchka ${run}`;

  const manager = await (await browser.newContext({ viewport: { width: 1024, height: 768 } })).newPage();
  await manager.goto(`${STAFF_APP}/menu`);
  await manager.getByLabel("Phone number").fill(MANAGER_PHONE);
  await manager.getByLabel("PIN").fill(PIN);
  await manager.getByRole("button", { name: "Sign in" }).click();
  await expect(manager.getByRole("heading", { name: "Menu", exact: true })).toBeVisible();

  await manager.getByLabel("Category name in English").fill(category);
  await manager.getByLabel("Category name in Bangla").fill(`ফুচকা ${run}`);
  await manager.getByRole("button", { name: "Add Category" }).click();

  const panel = manager.getByTestId("category").filter({ hasText: category });
  await panel.getByRole("button", { name: `+ Add a Menu Item to ${category}` }).click();
  await panel.getByLabel("Name in English").fill(dish);
  await panel.getByLabel("Name in Bangla").fill(`দই ফুচকা ${run}`);
  await panel.getByLabel("Short description in English").fill("Sweet yoghurt and tamarind");
  await panel.getByLabel("Long description in English").fill("Six crisp shells filled with spiced potato.");
  await panel.getByLabel("Ingredients in English").fill("Semolina, potato, yoghurt, tamarind");
  await panel.getByLabel("Price (taka)").fill("120");
  await panel.getByLabel("Serves", { exact: true }).fill("2");
  await panel.getByRole("button", { name: "Add Menu Item" }).click();
  await expect(panel.getByTestId("editor-item")).toHaveCount(1);

  await panel.getByRole("button", { name: `+ Add a Menu Item to ${category}` }).click();
  await panel.getByLabel("Name in English").fill(hiddenDish);
  await panel.getByLabel("Price (taka)").fill("150");
  await panel.getByLabel("Hidden: Guests don't see it").check();
  await panel.getByRole("button", { name: "Add Menu Item" }).click();
  await expect(panel.getByTestId("editor-item")).toHaveCount(2);

  await manager.getByText(/^Changes/).click();
  await expect(manager.getByText(`Added ${dish} to ${category} · Demo Manager`)).toBeVisible();

  const guest = await (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
  await guest.goto(TABLE_URL);
  await expect(guest.getByRole("link", { name: category })).toBeVisible();

  const row = guest.getByTestId("menu-item").filter({ hasText: dish });
  await expect(row).toContainText("Sweet yoghurt and tamarind");
  await expect(row).toContainText("Serves 2");
  await expect(row).toContainText("৳120");
  await expect(row.getByRole("button", { name: `Add ${dish}` })).toBeVisible();
  await expect(guest.getByText(hiddenDish)).toHaveCount(0);

  await row.getByRole("button", { name: new RegExp(dish) }).first().click();
  await expect(guest.getByRole("heading", { name: dish })).toBeVisible();
  await expect(guest.getByText("Six crisp shells filled with spiced potato.")).toBeVisible();
  await expect(guest.getByText("Semolina, potato, yoghurt, tamarind")).toBeVisible();

  // Bangla where the Restaurant wrote it; English where it didn't.
  await guest.getByRole("button", { name: "বাংলা" }).click();
  await expect(guest.getByRole("heading", { name: `দই ফুচকা ${run}` })).toBeVisible();
  await expect(guest.getByText("Six crisp shells filled with spiced potato.")).toBeVisible();
  await expect(guest.getByText("২ জনের জন্য")).toBeVisible();

  await guest.goBack();
  await expect(guest.getByRole("link", { name: `ফুচকা ${run}` })).toBeVisible();
});
