import { expect, request, test, type APIRequestContext, type Page } from "@playwright/test";
import { API, GUEST_APP } from "./apps";
import { joinTable, newTable } from "./table-code";

// The demo Restaurant the API seeds in Development, and its Manager.
const SLUG = "star-kabab";
const MANAGER_PHONE = "01700000001";
const PIN = "1234";

type ItemRequest = {
  categoryId: string;
  name: { en: string; bn: string | null };
  shortDescription: { en: null; bn: null };
  longDescription: { en: null; bn: null };
  ingredients: { en: null; bn: null };
  pricePoisha: number;
  servesMin: null;
  servesMax: null;
  hidden: boolean;
  recommended: boolean;
};

const none = { en: null, bn: null };

/** The demo Manager adds a Menu Item to the first Category over the API, as the Menu editor does. */
async function addItem(manager: APIRequestContext, name: string, recommended: boolean) {
  const menu = (await (await manager.get("/api/staff/menu")).json()) as { categories: { id: string }[] };
  const item: ItemRequest = {
    categoryId: menu.categories[0].id,
    name: { en: name, bn: null },
    shortDescription: none,
    longDescription: none,
    ingredients: none,
    pricePoisha: 20_000,
    servesMin: null,
    servesMax: null,
    hidden: false,
    recommended,
  };
  const added = await manager.post("/api/staff/menu/items", { data: item });
  expect(added.ok(), await added.text()).toBeTruthy();

  return { id: ((await added.json()) as { id: string }).id, item };
}

/** An Order at the Table: a Round Staff send for the Guests, then paid in cash at the counter. */
async function paidOrder(manager: APIRequestContext, tableId: string, menuItemId: string) {
  const sent = await manager.post(`/api/staff/tables/${tableId}/rounds`, {
    data: { id: crypto.randomUUID(), lines: [{ menuItemId, quantity: 1 }] },
  });
  expect(sent.ok(), await sent.text()).toBeTruthy();

  const bill = (await (await manager.get(`/api/staff/tables/${tableId}/bill`)).json()) as { owedPoisha: number };
  const paid = await manager.post(`/api/staff/tables/${tableId}/payments`, {
    data: { method: "Cash", amountPoisha: bill.owedPoisha },
  });
  expect(paid.ok(), await paid.text()).toBeTruthy();
}

/** Reloads the page until the worker has worked Popular out again: every 15 seconds in Development. */
async function untilPopular(page: Page, dish: string) {
  await expect(async () => {
    await page.reload();
    await expect(page.getByTestId("menu-item").filter({ hasText: dish })).toContainText("🔥 Popular", { timeout: 2_000 });
  }).toPass({ timeout: 60_000 });
}

test("Guests see the dishes other Tables really order, as Popular, at the Table, from a distance and in the finder", async ({
  browser,
}) => {
  test.setTimeout(150_000);

  const run = Math.random().toString(36).slice(2, 8);
  const dish = `Tehari ${run}`;
  const pick = `Chef's Firni ${run}`;

  const manager = await request.newContext({ baseURL: API });
  const signedIn = await manager.post("/api/staff/sign-in", { data: { phone: MANAGER_PHONE, pin: PIN } });
  expect(signedIn.ok()).toBeTruthy();

  const popular = await addItem(manager, dish, false);
  const recommended = await addItem(manager, pick, true);

  try {
    // ---- Five Tables' Orders with it are paid ----
    const table = await newTable();
    const tableId = (
      (await (await manager.get("/api/staff/tables")).json()) as { id: string; key: string }[]
    ).find((t) => t.key === table.key)!.id;
    for (let i = 0; i < 5; i++) {
      await paidOrder(manager, tableId, popular.id);
    }

    // ---- From a distance, on the public page: the badge, and the Popular chip first ----
    const guest = await (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
    await guest.goto(`${GUEST_APP}/r/${SLUG}`);
    await untilPopular(guest, dish);

    const chips = guest.getByRole("navigation", { name: "Categories" }).getByRole("link");
    await expect(chips.first()).toHaveText("🔥 Popular");
    await chips.first().click();

    // The Popular chip lists the Popular and the Recommended, each marked.
    const listed = guest.getByRole("region", { name: "🔥 Popular" }).getByTestId("popular-item");
    await expect(listed.filter({ hasText: dish })).toContainText("🔥 Popular");
    await expect(listed.filter({ hasText: pick })).toContainText("★ Recommended");
    await expect(listed.filter({ hasText: pick })).not.toContainText("🔥 Popular");

    // Its detail page shows the badge too.
    await listed.filter({ hasText: dish }).getByRole("button", { name: new RegExp(`^${dish}`) }).click();
    await expect(guest.getByRole("heading", { name: dish })).toBeVisible();
    await expect(guest.locator(".detail .labels")).toContainText("🔥 Popular");

    // ---- At the Table ----
    const atTable = await (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
    const visit = await newTable();
    await atTable.goto(`${GUEST_APP}/t/${visit.key}`);
    await joinTable(atTable, visit.key);
    await expect(atTable.getByTestId("menu-item").filter({ hasText: dish })).toContainText("🔥 Popular");
    await expect(atTable.getByRole("navigation", { name: "Categories" }).getByRole("link").first()).toHaveText(
      "🔥 Popular",
    );
    await expect(atTable.getByTestId("popular-item").filter({ hasText: pick })).toContainText("★ Recommended");

    // ---- In the finder, the Restaurant shows its top Popular dish ----
    await guest.goto(`${GUEST_APP}/?q=${encodeURIComponent("Star Kabab")}`);
    await expect(guest.locator(`a[href="/r/${SLUG}"]`)).toContainText("🔥 Popular:");
  } finally {
    // The demo Restaurant keeps its Menu, and has at most 5 Recommended: take this run's dishes off it.
    for (const { id, item } of [popular, recommended]) {
      await manager.put(`/api/staff/menu/items/${id}`, { data: { ...item, hidden: true, recommended: false } });
    }

    await manager.dispose();
  }
});
