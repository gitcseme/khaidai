import { expect, test } from "@playwright/test";
import { newTable } from "./arrange";
import { GUEST_APP } from "./apps";
import { joinTable } from "./people";

const DISH = "Kacchi Biryani";

test("a Guest who sends Rounds too fast is told to wait, and a Cart line stops at 20", async ({ page }) => {
  // A fresh Table, so no earlier run's Rounds or Carts are on it.
  const table = await newTable();
  await page.goto(`${GUEST_APP}/t/${table.key}`);
  await joinTable(page, table.key);

  // ---- The first Round goes; a second one straight after is told to wait, and the Cart stays ----
  await page.getByRole("button", { name: `Add ${DISH}` }).first().click();
  await page.getByRole("button", { name: /Send Round to kitchen · 1/ }).click();
  await expect(page.getByText("Round sent · Waiting for kitchen")).toBeVisible();

  await page.getByRole("button", { name: `Add ${DISH}` }).first().click();
  await page.getByRole("button", { name: /Send Round to kitchen · 1/ }).click();
  await expect(page.getByText(/You just sent a Round\. Wait \d+ seconds, then send again\./)).toBeVisible();
  await expect(page.getByTestId("cart-line")).toContainText(DISH);

  // ---- A line's quantity stops at 20, the most a Guest may send ----
  const more = page.getByRole("button", { name: `${DISH}: one more` });
  for (let i = 0; i < 19; i++) {
    await more.click();
  }
  await expect(page.getByTestId("cart-line")).toContainText("20");
  await expect(more).toBeDisabled();
});
