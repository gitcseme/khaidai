import { expect, request, test, type Browser } from "@playwright/test";
import { joinTable, newTable } from "./table-code";
import { staffSignedIn } from "./people";
import { API, GUEST_APP } from "./apps";

const DISH = "Kacchi Biryani";
const MANAGER_PHONE = "01700000001";
const KITCHEN_PHONE = "01700000007";
const PIN = "1234";

async function phone(browser: Browser) {
  return (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
}

/**
 * A dish of this run's own on the demo Menu, added by the demo Manager, so marking it Sold Out touches no other spec.
 */
async function newDish(name: string): Promise<string> {
  const manager = await request.newContext({ baseURL: API });

  try {
    await manager.post("/api/staff/sign-in", { data: { phone: MANAGER_PHONE, pin: PIN } });
    const category = await manager.post("/api/staff/menu/categories", {
      data: { name: { en: `Drinks ${name}`, bn: null }, servingHours: null, colour: null },
    });
    const none = { en: null, bn: null };
    const item = await manager.post("/api/staff/menu/items", {
      data: {
        categoryId: ((await category.json()) as { id: string }).id,
        name: { en: name, bn: null },
        shortDescription: none,
        longDescription: none,
        ingredients: none,
        pricePoisha: 8_000,
        servesMin: null,
        servesMax: null,
        hidden: false,
        optionGroups: [],
        tags: [],
        spiceLevel: null,
        recommended: false,
      },
    });
    expect(item.ok()).toBe(true);

    return ((await item.json()) as { id: string }).id;
  } finally {
    await manager.dispose();
  }
}

test("a Guest at the Table chooses the group's Plan: everyone's picks land in their Cart and go as one Round", async ({
  browser,
}) => {
  const run = Math.random().toString(36).slice(2, 7);
  const borhani = `Borhani ${run}`;
  await newDish(borhani);
  const planName = `Friday ${run}`;
  const table = await newTable();

  // ---- At home, Asha starts a Plan with Kacchi, and Rafi joins and picks Kacchi and the Borhani ----
  const asha = await phone(browser);
  await asha.goto(`${GUEST_APP}/r/star-kabab`);
  await asha.getByRole("button", { name: `Plan ${DISH}` }).first().click();
  const start = asha.getByRole("dialog", { name: "Start a Plan" });
  await start.getByLabel("Plan name").fill(planName);
  await start.getByLabel(/Your name/).fill("Asha");
  await start.getByRole("button", { name: `Start Plan and add ${DISH}` }).click();
  const share = asha.getByRole("dialog", { name: `Share “${planName}”` });
  const planUrl = (await share.getByTestId("plan-url").textContent())!.replace(/^https?:\/\/[^/]+/, GUEST_APP);
  const code = (await share.getByTestId("plan-code").textContent())!;
  await share.getByRole("button", { name: "Close" }).click();

  const rafi = await phone(browser);
  await rafi.goto(planUrl);
  const join = rafi.getByRole("dialog", { name: `Join “${planName}”` });
  await join.getByLabel("Your name").fill("Rafi");
  await join.getByRole("button", { name: "Join Plan" }).click();
  await rafi.getByRole("tab", { name: "Menu" }).click();
  await rafi.getByRole("button", { name: `Plan ${borhani}` }).click();
  await rafi.getByRole("button", { name: `Plan ${DISH}` }).first().click();
  await expect(rafi.getByRole("button", { name: "Plan · 3 items · 2 people ›" })).toBeVisible();

  // ---- At the Restaurant the Borhani has sold out ----
  const kitchen = await staffSignedIn(browser, "/kitchen", KITCHEN_PHONE);
  await kitchen.locator("summary", { hasText: "Sold Out" }).click();
  const soldOut = kitchen.getByTestId("sold-out-item").filter({ hasText: borhani });
  await kitchen.getByRole("button", { name: `Mark ${borhani} Sold Out` }).click();
  await expect(soldOut).toContainText("Sold out today");

  // ---- Asha's phone opened the Plan: right after the Table Code, Choose Plan pops up with it ----
  await asha.goto(`${GUEST_APP}/t/${table.key}`);
  await joinTable(asha, table.key, "Asha");
  const choose = asha.getByRole("dialog", { name: "Choose Plan" });
  await expect(choose.getByRole("button", { name: `${planName} · 3 items · 2 people` })).toBeVisible();

  // "Not now" closes it; the Choose Plan button stays on the Menu.
  await choose.getByRole("button", { name: "Not now, I'll pick here" }).click();
  await expect(choose).toHaveCount(0);
  await asha.getByRole("button", { name: "Choose Plan" }).click();

  // A code for no Plan here is refused; then she chooses hers from the list.
  await choose.getByLabel("Plan Code or Plan link").fill("ZZZZZZ");
  await choose.getByRole("button", { name: "Choose" }).click();
  await expect(choose.getByRole("alert")).toContainText("Wrong code. 4 tries left.");
  await choose.getByRole("button", { name: `${planName} · 3 items · 2 people` }).click();
  await expect(choose).toHaveCount(0);

  // ---- What changed: the Borhani is sold out. Everyone's picks are in her Cart, marked with who picked them ----
  const changes = asha.getByRole("dialog", { name: "What changed" });
  await expect(changes).toContainText(`${borhani}: Sold out today`);
  await changes.getByRole("button", { name: "OK" }).click();

  const lines = asha.getByTestId("cart-line");
  await expect(lines).toHaveCount(3);
  await expect(lines.filter({ hasText: "picked by Asha" })).toContainText(DISH);
  await expect(lines.filter({ hasText: "picked by Rafi" }).filter({ hasText: DISH })).toHaveCount(1);
  const disabled = lines.filter({ hasText: borhani });
  await expect(disabled).toContainText("Sold out today");
  await expect(disabled).toHaveClass(/disabled/);

  // The disabled line is never sent and not in the total: 2 × ৳420.
  await expect(asha.getByRole("button", { name: /Send Round to kitchen · 2 · ৳840/ })).toBeVisible();

  // ---- Back in stock before she sends: the line comes back, and the whole Plan goes as one Round ----
  await kitchen.getByRole("button", { name: `Put ${borhani} back on sale` }).click();
  await expect(soldOut).not.toContainText("Sold out today");
  await expect(disabled).not.toHaveClass(/disabled/, { timeout: 20_000 });
  await asha.getByRole("button", { name: /Send Round to kitchen · 3 · ৳920/ }).click();
  await expect(asha.getByText("Round sent · Waiting for kitchen")).toBeVisible();

  // ---- The Plan is not used up: a friend at another Table can choose it by its code ----
  const mina = await phone(browser);
  const other = await newTable();
  await mina.goto(`${GUEST_APP}/t/${other.key}`);
  await joinTable(mina, other.key, "Mina");
  await mina.getByRole("button", { name: "Choose Plan" }).click();
  const minasChoose = mina.getByRole("dialog", { name: "Choose Plan" });
  await minasChoose.getByLabel("Plan Code or Plan link").fill(code.toLowerCase());
  await minasChoose.getByRole("button", { name: "Choose" }).click();
  await expect(mina.getByTestId("cart-line")).toHaveCount(3);
  const minasSend = mina.getByRole("button", { name: /Send Round to kitchen · 3 · ৳920/ });
  await expect(minasSend).toBeVisible();

  // Choosing it again, now from her list, puts the same picks in her Cart: it never doubles them.
  await mina.getByRole("button", { name: "Choose Plan" }).click();
  await minasChoose.getByRole("button", { name: `${planName} · 3 items · 2 people` }).click();
  await expect(minasChoose).toHaveCount(0);
  await expect(mina.getByTestId("cart-line")).toHaveCount(3);
  await expect(minasSend).toBeVisible();
});
