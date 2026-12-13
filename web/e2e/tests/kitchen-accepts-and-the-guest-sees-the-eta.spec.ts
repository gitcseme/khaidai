import { expect, test } from "@playwright/test";
import { newTable } from "./arrange";
import { guestPhone, KITCHEN, staffSignedIn } from "./people";

const DISH = "Kacchi Biryani";

test("the Kitchen starts its shift, Accepts a Round with an ETA, marks it Ready, and the Guest follows it", async ({
  browser,
}) => {
  // A fresh Table, so this run's Round is the only one on it.
  const table = await newTable();

  // ---- The wall tablet: sign in as the demo Kitchen Staff member and start the shift ----
  const kitchen = await staffSignedIn(browser, "/kitchen", KITCHEN);

  await kitchen.getByRole("button", { name: "Start shift" }).click();
  await expect(kitchen.getByRole("button", { name: "Start shift" })).toHaveCount(0);
  await expect(kitchen.getByText("Offline")).toBeHidden();
  await expect(kitchen.getByText("Sound is blocked")).toBeHidden();

  // ---- A Guest sends a Round ----
  const guest = await guestPhone(browser, table.key);
  await guest.getByRole("button", { name: `Add ${DISH}` }).first().click();
  await guest.getByRole("button", { name: /Send Round to kitchen · 1/ }).click();
  await expect(guest.getByText("Round sent · Waiting for kitchen")).toBeVisible();
  await guest.getByRole("tab", { name: /Order/ }).click();
  const guestRound = guest.getByTestId("order-round");
  await expect(guestRound).toContainText("Waiting for kitchen");

  // ---- It rings on the Kitchen screen until Accepted ----
  const round = kitchen.getByTestId("kitchen-round").filter({ hasText: `Table ${table.label}` });
  await expect(round).toContainText("New");
  await expect(round).toContainText("by Asha");
  await expect(kitchen.getByTestId("ringing")).toBeVisible();

  await round.getByRole("button", { name: "Accept · 15 min" }).click();
  await expect(round).toContainText("Cooking · ~15 min");
  await expect(round.getByRole("button", { name: /Undo Accept/ })).toBeVisible();

  // ---- The Guest is told, live, and sees the countdown ----
  await expect(guest.getByRole("status").filter({ hasText: "Round 1 is cooking · ~15 min" })).toBeVisible();
  await expect(guestRound).toContainText("Cooking · ~15 min");

  // ---- A new ETA reaches the Guest too ----
  await round.getByRole("button", { name: "New ETA · 20 min" }).click();
  await expect(guestRound).toContainText("Cooking · ~20 min");

  // ---- Ready ----
  await round.getByRole("button", { name: "Ready" }).click();
  await expect(round).toContainText("Ready");
  await expect(guest.getByRole("status").filter({ hasText: "Round 1 is Ready" })).toBeVisible();
  await expect(guestRound).toContainText("Ready");

  // ---- A mis-tap is harmless: Undo within about 10 seconds puts it back to cooking ----
  await round.getByRole("button", { name: /Undo Ready/ }).click();
  await expect(guestRound).toContainText("Cooking · ~20 min");
});
