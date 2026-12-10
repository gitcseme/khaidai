import { expect, test } from "@playwright/test";
import { STAFF_APP } from "./apps";

// The demo Manager the API seeds in Development.
const MANAGER_PHONE = "01700000001";
const PIN = "1234";

test("a Manager adds a Waiter, who claims the account; the Manager clears the PIN and deactivates them", async ({
  browser,
}) => {
  const waiterPhone = `014${String(Math.floor(Math.random() * 100_000_000)).padStart(8, "0")}`;

  const manager = await (await browser.newContext({ viewport: { width: 1024, height: 768 } })).newPage();
  await manager.goto(`${STAFF_APP}/team`);
  await manager.getByLabel("Phone number").fill(MANAGER_PHONE);
  await manager.getByLabel("PIN").fill(PIN);
  await manager.getByRole("button", { name: "Sign in" }).click();
  await expect(manager.getByRole("heading", { name: "Team" })).toBeVisible();

  // Only an Owner manages a Manager, so the Manager can't change their own Roles or PIN.
  const self = manager.getByTestId("team-member").filter({ hasText: MANAGER_PHONE });
  await expect(self).toBeVisible();
  await expect(self.getByRole("button", { name: "Change Roles" })).toHaveCount(0);
  await expect(self.getByRole("button", { name: "Clear PIN" })).toHaveCount(0);

  await manager.getByLabel("Name").fill("Jamal");
  await manager.getByLabel("Mobile number").fill(waiterPhone);
  await manager.getByRole("checkbox", { name: "Waiter" }).check();
  await manager.getByRole("button", { name: "Add", exact: true }).click();
  const jamal = manager.getByTestId("team-member").filter({ hasText: waiterPhone });
  await expect(jamal).toContainText("Chooses a PIN by");

  const waiter = await (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
  await waiter.goto(`${STAFF_APP}/`);
  await waiter.getByRole("button", { name: "New here? Choose your PIN" }).click();
  await waiter.getByLabel("Phone number").fill(waiterPhone);
  await waiter.getByLabel("New 4-digit PIN").fill("4821");
  await waiter.getByRole("button", { name: "Save PIN and sign in" }).click();
  await expect(waiter.getByText("Jamal · Waiter")).toBeVisible();

  await manager.reload();
  await expect(jamal).not.toContainText("Chooses a PIN by");

  await jamal.getByRole("button", { name: "Clear PIN" }).click();
  await expect(jamal).toContainText("Chooses a PIN by");
  await waiter.reload();
  await expect(waiter.getByRole("heading", { name: "Staff sign in" })).toBeVisible();

  await jamal.getByRole("button", { name: "Deactivate" }).click();
  await expect(jamal).toContainText("Deactivated");
  await expect(jamal.getByRole("button", { name: "Reactivate" })).toBeVisible();
});
