import { expect, test } from "@playwright/test";
import { choosePinAndSignIn, MANAGER, newPhone, staffSignedIn } from "./people";

test("a Manager adds a Waiter, who claims the account; the Manager clears the PIN and deactivates them", async ({
  browser,
}) => {
  const waiterPhone = `014${String(Math.floor(Math.random() * 100_000_000)).padStart(8, "0")}`;

  const manager = await staffSignedIn(browser, "/team", MANAGER);
  await expect(manager.getByRole("heading", { name: "Team" })).toBeVisible();

  // Only an Owner manages a Manager, so the Manager can't change their own Roles or PIN.
  const self = manager.getByTestId("team-member").filter({ hasText: MANAGER.phone });
  await expect(self).toBeVisible();
  await expect(self.getByRole("button", { name: "Change Roles" })).toHaveCount(0);
  await expect(self.getByRole("button", { name: "Clear PIN" })).toHaveCount(0);

  await manager.getByLabel("Name").fill("Jamal");
  await manager.getByLabel("Mobile number").fill(waiterPhone);
  await manager.getByRole("checkbox", { name: "Waiter" }).check();
  await manager.getByRole("button", { name: "Add", exact: true }).click();
  const jamal = manager.getByTestId("team-member").filter({ hasText: waiterPhone });
  await expect(jamal).toContainText("Chooses a PIN by");

  const waiter = await newPhone(browser);
  await choosePinAndSignIn(waiter, "/", waiterPhone);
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
