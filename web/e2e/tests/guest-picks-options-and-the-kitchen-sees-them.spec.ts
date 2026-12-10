import { expect, test, type Browser } from "@playwright/test";
import { joinTable } from "./table-code";
import { GUEST_APP, STAFF_APP } from "./apps";

// The demo Staff the API seeds in Development, and the demo Restaurant's Table.
const MANAGER_PHONE = "01700000001";
const KITCHEN_PHONE = "01700000007";
const PIN = "1234";
const TABLE_URL = `${GUEST_APP}/t/demo-7`;

async function signedIn(browser: Browser, url: string, phone: string) {
  const page = await (await browser.newContext({ viewport: { width: 1024, height: 768 } })).newPage();
  await page.goto(url);
  await page.getByLabel("Phone number").fill(phone);
  await page.getByLabel("PIN").fill(PIN);
  await page.getByRole("button", { name: "Sign in" }).click();

  return page;
}

test("a Manager gives a Menu Item Option Groups; a Guest picks Options and a note; the Kitchen sees them", async ({
  browser,
}) => {
  // The demo Restaurant's Menu stays between runs, so this run's names are its own.
  const run = Math.random().toString(36).slice(2, 7);
  const category = `Grill ${run}`;
  const dish = `Chicken Tikka ${run}`;

  // ---- The Manager adds the dish with a required Portion and up to 2 Extras ----
  const manager = await signedIn(browser, `${STAFF_APP}/menu`, MANAGER_PHONE);
  await expect(manager.getByRole("heading", { name: "Menu", exact: true })).toBeVisible();

  await manager.getByLabel("Category name in English").fill(category);
  await manager.getByRole("button", { name: "Add Category" }).click();

  const panel = manager.getByTestId("category").filter({ hasText: category });
  await panel.getByRole("button", { name: `+ Add a Menu Item to ${category}` }).click();
  await panel.getByLabel("Name in English").fill(dish);
  await panel.getByLabel("Price (taka)").fill("200");
  await panel.getByLabel("Serves", { exact: true }).fill("1");

  await panel.getByRole("button", { name: "+ Add an Option Group" }).click();
  const portion = panel.getByTestId("option-group").nth(0);
  await portion.getByLabel("Group name in English").fill("Portion");
  await portion.getByLabel("Group name in Bangla").fill("পরিমাণ");
  await portion.getByLabel("Required").check();
  await portion.getByTestId("option").nth(0).getByLabel("Option name in English").fill("Half");
  await portion.getByRole("button", { name: "+ Add an Option" }).click();
  const full = portion.getByTestId("option").nth(1);
  await full.getByLabel("Option name in English").fill("Full");
  await full.getByLabel("Adds (taka)").fill("150");
  await full.getByLabel("Serves instead").fill("2");

  await panel.getByRole("button", { name: "+ Add an Option Group" }).click();
  const extras = panel.getByTestId("option-group").nth(1);
  await extras.getByLabel("Group name in English").fill("Extras");
  await extras.getByLabel("Guests pick").selectOption("several");
  await extras.getByLabel("At most").fill("2");
  for (const [i, [name, taka]] of [["Mint chutney", "20"], ["Naan", "40"], ["Salad", "30"]].entries()) {
    if (i > 0) {
      await extras.getByRole("button", { name: "+ Add an Option" }).click();
    }
    const option = extras.getByTestId("option").nth(i);
    await option.getByLabel("Option name in English").fill(name);
    await option.getByLabel("Adds (taka)").fill(taka);
  }

  await panel.getByRole("button", { name: "Add Menu Item" }).click();
  await expect(panel.getByTestId("editor-item")).toHaveCount(1);

  // ---- A Guest picks, sees the price and serves-N follow, adds a note and sends ----
  const guest = await (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
  await guest.goto(TABLE_URL);
  await joinTable(guest, "demo-7");
  await guest.getByRole("button", { name: `Add ${dish}` }).click();
  await expect(guest.getByRole("heading", { name: dish })).toBeVisible();

  const addToCart = guest.getByRole("button", { name: /Add to Cart/ });
  await expect(addToCart).toBeDisabled();
  await expect(addToCart).toContainText("৳200");

  await guest.getByRole("radio", { name: /Full/ }).check();
  await expect(addToCart).toBeEnabled();
  await expect(addToCart).toContainText("৳350");
  await expect(guest.getByText("Serves 2")).toBeVisible();

  await guest.getByRole("checkbox", { name: /Naan/ }).check();
  await guest.getByRole("checkbox", { name: /Salad/ }).check();
  await expect(guest.getByRole("checkbox", { name: /Mint chutney/ })).toBeDisabled();
  await expect(addToCart).toContainText("৳420");

  await guest.getByLabel("Note for the kitchen").fill("less spicy");
  await addToCart.click();

  await expect(guest.getByText("Full · Naan · Salad")).toBeVisible();
  await guest.getByRole("button", { name: /Send Round to kitchen · 1 · ৳420/ }).click();
  await expect(guest.getByText("Round sent · Waiting for kitchen")).toBeVisible();

  // ---- The Kitchen sees the line with its Options and note ----
  const kitchen = await signedIn(browser, `${STAFF_APP}/kitchen`, KITCHEN_PHONE);
  const round = kitchen.getByTestId("kitchen-round").filter({ hasText: dish });
  await expect(round).toContainText(`1× ${dish}`);
  await expect(round).toContainText("Full · Naan · Salad");
  await expect(round).toContainText("less spicy");
});
