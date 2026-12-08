import { expect, test, type Browser } from "@playwright/test";
import { joinTable, newTable } from "./table-code";

const GUEST_APP = "http://localhost:3000";
const DISH = "Kacchi Biryani";

async function phone(browser: Browser) {
  return (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
}

test("two phones at a Table see each other's picks live, copy one with Me too, and follow every Round", async ({
  browser,
}) => {
  // A fresh Table, so no earlier run's Rounds or Carts are on it.
  const table = await newTable();

  const asha = await phone(browser);
  await asha.goto(`${GUEST_APP}/t/${table.key}`);
  await joinTable(asha, table.key, "Asha");

  const rafi = await phone(browser);
  await rafi.goto(`${GUEST_APP}/t/${table.key}`);
  await joinTable(rafi, table.key, "Rafi");

  // The bottom tabs are there on every phone.
  for (const tab of ["Menu", "Order", "Bill"]) {
    await expect(rafi.getByRole("tab", { name: tab })).toBeVisible();
  }

  // ---- Asha picks; Rafi sees it live, in the strip and on the Menu row ----
  await asha.getByRole("button", { name: `Add ${DISH}` }).first().click();

  await expect(rafi.getByText(`Asha just picked ${DISH}`)).toBeVisible();
  const row = rafi.getByTestId("menu-item").filter({ hasText: DISH }).first();
  await expect(row).toContainText("Asha picked this");

  // ---- Rafi copies her pick with Me too from the Order tab's "Picking now" ----
  await rafi.getByRole("tab", { name: "Order" }).click();
  const picking = rafi.getByTestId("picking-now").filter({ hasText: "Asha" });
  await expect(picking).toContainText(`1× ${DISH}`);
  await picking.getByRole("button", { name: `Me too: ${DISH} (Asha)` }).click();
  await expect(rafi.getByRole("button", { name: /Send Round to kitchen · 1/ })).toBeVisible();

  // ---- Reviewing his Cart, Asha's is folded into one line that opens on tap ----
  await rafi.getByRole("tab", { name: "Menu" }).click();
  const folded = rafi.getByTestId("folded-cart").filter({ hasText: "Asha" });
  await expect(folded).toContainText("1 picked");
  await expect(folded.getByRole("button", { name: `Me too: ${DISH} (Asha)` })).toHaveCount(0);
  await folded.getByRole("button", { name: /Asha/ }).click();
  await expect(folded.getByRole("button", { name: `Me too: ${DISH} (Asha)` })).toBeVisible();

  // Only Asha's phone changes Asha's Cart: Rafi's Me too left hers as it was.
  await expect(asha.getByRole("button", { name: /Send Round to kitchen · 1/ })).toBeVisible();

  // ---- Asha sends; every phone follows the Round on the Order tab ----
  await asha.getByRole("button", { name: /Send Round to kitchen · 1/ }).click();
  await expect(asha.getByText("Round sent · Waiting for kitchen")).toBeVisible();

  await rafi.getByRole("tab", { name: /Order/ }).click();
  const round = rafi.getByTestId("order-round");
  await expect(round).toHaveCount(1);
  await expect(round).toContainText("Round 1");
  await expect(round).toContainText("by Asha");
  await expect(round).toContainText(`1× ${DISH}`);
  await expect(round).toContainText("Waiting for kitchen");
  await expect(rafi.getByTestId("picking-now")).toHaveCount(0);

  await asha.getByRole("tab", { name: /Order/ }).click();
  await expect(asha.getByTestId("order-round")).toContainText("by you");

  // ---- The detail page tells Rafi the Table has ordered it already ----
  await rafi.getByRole("tab", { name: "Menu" }).click();
  await rafi.getByTestId("menu-item").filter({ hasText: DISH }).first().getByRole("button").first().click();
  await expect(rafi.getByText("Your Table has already ordered 1× of this.")).toBeVisible();

  await rafi.getByRole("tab", { name: "Bill" }).click();
  await expect(rafi.getByRole("heading", { name: "Bill" })).toBeVisible();
});
