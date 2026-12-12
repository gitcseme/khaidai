import { expect, test, type Page } from "@playwright/test";
import { newTable } from "./arrange";
import { guestPhone, KITCHEN, MANAGER, staffSignedIn } from "./people";

const DISH = "Kacchi Biryani";

async function setEscalationTime(manager: Page, minutes: number) {
  await manager.getByRole("link", { name: "Settings" }).click();
  await manager.getByLabel(/Escalation time/).fill(String(minutes));
  await manager.getByRole("button", { name: "Save settings" }).click();
  await expect(manager.getByRole("status").filter({ hasText: "Saved" })).toBeVisible();
}

test("a Round the Kitchen hasn't Accepted in time is raised on the Manager's Alerts screen until it is Accepted", async ({
  browser,
}) => {
  // The worker checks every 15 seconds, after an escalation time of at least a minute.
  test.setTimeout(180_000);

  // A fresh Table, so this run's Round is the only one on it.
  const table = await newTable();

  // ---- The Manager shortens the escalation time to 1 minute ----
  const manager = await staffSignedIn(browser, "/settings", MANAGER);
  await expect(manager.getByLabel(/Escalation time/)).toBeVisible();
  await setEscalationTime(manager, 1);

  try {
    await manager.getByRole("link", { name: "Alerts" }).click();
    await expect(manager.getByRole("heading", { name: "Alerts" })).toBeVisible();
    await expect(manager.getByText("Offline")).toBeHidden();

    // ---- A Guest sends a Round, and nobody Accepts it ----
    const guest = await guestPhone(browser, table.key);
    await guest.getByRole("button", { name: `Add ${DISH}` }).first().click();
    await guest.getByRole("button", { name: /Send Round to kitchen · 1/ }).click();
    await expect(guest.getByText("Round sent · Waiting for kitchen")).toBeVisible();

    const late = manager.getByTestId("late-round").filter({ hasText: `Table ${table.label}` });
    await expect(late).toHaveCount(0);

    // ---- After a minute the server raises it on the Manager's screen, live ----
    await expect(late).toBeVisible({ timeout: 120_000 });
    await expect(late).toContainText("by Asha");
    await expect(late).toContainText("for the Kitchen");

    // ---- The Kitchen Accepts it, and it comes off the Alerts screen ----
    const kitchen = await staffSignedIn(browser, "/kitchen", KITCHEN);
    await kitchen
      .getByTestId("kitchen-round")
      .filter({ hasText: `Table ${table.label}` })
      .getByRole("button", { name: "Accept · 15 min" })
      .click();

    await expect(late).toHaveCount(0);
  } finally {
    // The demo Restaurant goes back to the default for the other specs.
    await setEscalationTime(manager, 3);
  }
});
