import { expect, test } from "@playwright/test";

test("a Guest's Round appears live on the Kitchen screen", async ({ browser }) => {
  const kitchenContext = await browser.newContext({ viewport: { width: 1024, height: 768 } });
  const kitchen = await kitchenContext.newPage();

  // Signed in as the demo Kitchen Staff member the API seeds in Development.
  await kitchen.goto("http://localhost:5173/kitchen");
  await kitchen.getByLabel("Phone number").fill("01700000007");
  await kitchen.getByLabel("PIN").fill("1234");
  await kitchen.getByRole("button", { name: "Sign in" }).click();
  await expect(kitchen.getByRole("heading", { name: "Kitchen" })).toBeVisible();
  await expect(kitchen.getByText("Offline")).toBeHidden();
  await expect(kitchen.getByText("Loading the queue…")).toBeHidden();

  const before = await kitchen.getByTestId("kitchen-round").count();

  const guestContext = await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true });
  const guest = await guestContext.newPage();

  await guest.goto("http://localhost:3000/t/demo-7");
  await expect(guest.getByRole("heading", { name: "Star Kabab" })).toBeVisible();

  await guest.getByRole("button", { name: "Add Kacchi Biryani" }).click();
  await guest.getByRole("button", { name: "Add one more Kacchi Biryani" }).click();
  await guest.getByRole("button", { name: /Send Round to kitchen · 2/ }).click();
  await expect(guest.getByText("Round sent · Waiting for kitchen")).toBeVisible();

  // No reload: the Kitchen screen learns about the Round from a live hint.
  await expect(kitchen.getByTestId("kitchen-round")).toHaveCount(before + 1);
  await expect(kitchen.getByTestId("kitchen-round").last()).toContainText("2× Kacchi Biryani");
});

test("the Table page arrives with its Menu already in the HTML", async ({ request }) => {
  const response = await request.get("http://localhost:3000/t/demo-7");
  const html = await response.text();

  expect(html).toContain("Star Kabab");
  expect(html).toContain("Kacchi Biryani");
  expect(html).not.toContain("Loading the Menu");
});
