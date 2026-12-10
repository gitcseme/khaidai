import { expect, test, type Browser, type Page } from "@playwright/test";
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

/** An hour of today in Bangladesh (UTC+6), `hoursFromNow` on from now: "09:00". */
function dhakaHour(hoursFromNow: number) {
  const hour = (new Date(Date.now() + 6 * 3_600_000).getUTCHours() + hoursFromNow) % 24;

  return `${String(hour).padStart(2, "0")}:00`;
}

async function addItem(
  page: Page,
  category: string,
  item: { name: string; taka: string; tags?: string[]; spice?: string; recommended?: boolean },
) {
  const panel = page.getByTestId("category").filter({ hasText: category });
  await panel.getByRole("button", { name: `+ Add a Menu Item to ${category}` }).click();
  await panel.getByLabel("Name in English").fill(item.name);
  await panel.getByLabel("Price (taka)").fill(item.taka);
  for (const tag of item.tags ?? []) {
    await panel.getByLabel(tag, { exact: true }).check();
  }
  if (item.spice) {
    await panel.getByLabel("Spice level").selectOption(item.spice);
  }
  if (item.recommended) {
    await panel.getByLabel(/^Recommended/).check();
  }
  await panel.getByRole("button", { name: "Add Menu Item" }).click();
  await expect(panel.getByTestId("editor-item").filter({ hasText: item.name })).toBeVisible();
}

test("Guests see tags and Recommended, filter by Vegetarian and No beef, and can't add what is Sold Out or not served now", async ({
  browser,
}) => {
  // The demo Restaurant's Menu stays between runs, so this run's names are its own.
  const run = Math.random().toString(36).slice(2, 7);
  const mains = `Curries ${run}`;
  const lateNight = `Late night ${run}`;
  const shobji = `Shobji ${run}`;
  const beef = `Beef Bhuna ${run}`;
  const prawn = `Prawn Malai ${run}`;
  const shawarma = `Shawarma ${run}`;

  // Served from two hours from now: whatever the time of the run, the Guest is outside them.
  const from = dhakaHour(2);
  const until = dhakaHour(3);

  // ---- The Manager builds the Menu: tags, spice, a Recommended pick and Serving Hours ----
  const manager = await signedIn(browser, `${STAFF_APP}/menu`, MANAGER_PHONE);
  await expect(manager.getByRole("heading", { name: "Menu", exact: true })).toBeVisible();

  await manager.getByLabel("Category name in English").fill(mains);
  await manager.getByRole("button", { name: "Add Category" }).click();
  await expect(manager.getByTestId("category").filter({ hasText: mains })).toBeVisible();
  await manager.getByLabel("Category name in English").fill(lateNight);
  await manager.getByLabel("Served from (optional)").fill(from);
  await manager.getByLabel("Served until").fill(until);
  await manager.getByRole("button", { name: "Add Category" }).click();
  await expect(manager.getByTestId("category").filter({ hasText: lateNight })).toContainText(`Served ${from}–${until}`);

  await addItem(manager, mains, { name: shobji, taka: "180", tags: ["Vegetarian"], spice: "1", recommended: true });

  try {
    await addItem(manager, mains, { name: beef, taka: "380", tags: ["Contains beef"], spice: "3" });
    await addItem(manager, mains, { name: prawn, taka: "450", tags: ["Contains seafood"] });
    await addItem(manager, lateNight, { name: shawarma, taka: "220" });

    // ---- Kitchen marks the prawns Sold Out ----
    const kitchen = await signedIn(browser, `${STAFF_APP}/kitchen`, KITCHEN_PHONE);
    await kitchen.locator("summary", { hasText: "Sold Out" }).click();
    await kitchen.getByRole("button", { name: `Mark ${prawn} Sold Out` }).click();
    await expect(kitchen.getByTestId("sold-out-item").filter({ hasText: prawn })).toContainText("Sold out today");

    // ---- The Guest sees what each dish is, and what they can't order now ----
    const guest = await (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
    await guest.goto(TABLE_URL);
    const row = (name: string) => guest.getByTestId("menu-item").filter({ hasText: name });

    await expect(row(shobji)).toContainText("★ Recommended");
    await expect(row(shobji)).toContainText("Vegetarian");
    await expect(row(shobji)).toContainText("Spicy 🌶");
    await expect(row(beef)).toContainText("Contains beef");
    await expect(row(beef)).toContainText("Spicy 🌶🌶🌶");

    await expect(row(prawn)).toContainText("Sold out today");
    await expect(row(prawn).getByRole("button", { name: `Add ${prawn}` })).toHaveCount(0);
    await expect(row(shawarma)).toContainText(`available from ${from.replace(/^0/, "")}`);
    await expect(row(shawarma).getByRole("button", { name: `Add ${shawarma}` })).toHaveCount(0);
    await expect(row(shobji).getByRole("button", { name: `Add ${shobji}` })).toBeVisible();

    // The detail page says so too, and won't add it.
    await row(prawn).getByRole("button", { name: new RegExp(prawn) }).click();
    await expect(guest.getByRole("heading", { name: prawn })).toBeVisible();
    await expect(guest.getByText("Sold out today")).toBeVisible();
    await expect(guest.getByRole("button", { name: /Add to Cart/ })).toBeDisabled();
    await guest.getByRole("button", { name: "← Menu" }).click();

    // ---- Filters: Vegetarian, then No beef ----
    const filters = guest.getByRole("group", { name: "Filters" });
    await filters.getByRole("button", { name: "Vegetarian" }).click();
    await expect(row(shobji)).toBeVisible();
    await expect(row(beef)).toHaveCount(0);
    await expect(row(prawn)).toHaveCount(0);

    await filters.getByRole("button", { name: "Vegetarian" }).click();
    await filters.getByRole("button", { name: "No beef" }).click();
    await expect(row(shobji)).toBeVisible();
    await expect(row(prawn)).toBeVisible();
    await expect(row(beef)).toHaveCount(0);
  } finally {
    // The demo Restaurant keeps its Menu, and has at most 5 Recommended: give this run's pick back.
    const panel = manager.getByTestId("category").filter({ hasText: mains });
    await panel.getByTestId("editor-item").filter({ hasText: shobji }).getByRole("button", { name: "Edit" }).click();
    await panel.getByLabel(/^Recommended/).uncheck();
    await panel.getByRole("button", { name: "Save" }).click();
    await expect(panel.getByTestId("editor-item").filter({ hasText: shobji })).not.toContainText("Recommended");
  }
});
