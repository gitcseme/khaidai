import { expect, test } from "@playwright/test";
import { joinTable } from "./table-code";
import { GUEST_APP, STAFF_APP } from "./apps";

test("a Guest's Round appears live on the Kitchen screen", async ({ browser }) => {
  const kitchenContext = await browser.newContext({ viewport: { width: 1024, height: 768 } });
  const kitchen = await kitchenContext.newPage();

  // Signed in as the demo Kitchen Staff member the API seeds in Development.
  await kitchen.goto(`${STAFF_APP}/kitchen`);
  await kitchen.getByLabel("Phone number").fill("01700000007");
  await kitchen.getByLabel("PIN").fill("1234");
  await kitchen.getByRole("button", { name: "Sign in" }).click();
  await expect(kitchen.getByRole("heading", { name: "Kitchen" })).toBeVisible();
  await expect(kitchen.getByText("Offline")).toBeHidden();
  await expect(kitchen.getByText("Loading the queue…")).toBeHidden();

  // Other specs send Rounds to the same demo Table meanwhile, so this run's Round carries a note of its own.
  const note = `run ${Math.random().toString(36).slice(2, 7)}`;
  const round = kitchen.getByTestId("kitchen-round").filter({ hasText: note });
  await expect(round).toHaveCount(0);

  const guestContext = await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true });
  const guest = await guestContext.newPage();

  await guest.goto(`${GUEST_APP}/t/demo-7`);
  await joinTable(guest, "demo-7");
  await expect(guest.getByRole("heading", { name: "Star Kabab" })).toBeVisible();

  await guest.getByTestId("menu-item").filter({ hasText: "Kacchi Biryani" }).getByRole("button", { name: /Kacchi Biryani/ }).first().click();
  await guest.getByLabel("Note for the kitchen").fill(note);
  await guest.getByRole("button", { name: /Add to Cart/ }).click();
  await guest.getByRole("button", { name: `Kacchi Biryani, ${note}: one more` }).click();
  await guest.getByRole("button", { name: /Send Round to kitchen · 2/ }).click();
  await expect(guest.getByText("Round sent · Waiting for kitchen")).toBeVisible();

  // No reload: the Kitchen screen learns about the Round from a live hint.
  await expect(round).toHaveCount(1);
  await expect(round).toContainText("2× Kacchi Biryani");
});

test("the Table page arrives with its Menu already in the HTML", async ({ request }) => {
  const response = await request.get(`${GUEST_APP}/t/demo-7`);
  const html = await response.text();

  expect(html).toContain("Star Kabab");
  expect(html).toContain("Kacchi Biryani");
  expect(html).not.toContain("Loading the Menu");
});
