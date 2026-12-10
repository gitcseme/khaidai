import { expect, test } from "@playwright/test";
import { newTable } from "./table-code";
import { guestPhone, staffSignedIn } from "./people";

const KITCHEN_PHONE = "01700000007"; // "Demo Kitchen": every Role sends Table Messages, the Kitchen too

test("Staff send a Table Message, and every phone at the Table shows it from the Restaurant", async ({ browser }) => {
  const kitchen = await staffSignedIn(browser, "/tables", KITCHEN_PHONE);
  await expect(kitchen.getByRole("heading", { name: "Tables" })).toBeVisible();

  const table = await newTable();
  const asha = await guestPhone(browser, table.key, "Asha");
  const rafi = await guestPhone(browser, table.key, "Rafi");
  await rafi.getByRole("button", { name: "বাংলা" }).click();

  // ---- One tap on a preset from the Table's card ----
  await kitchen.reload();
  const row = kitchen.getByTestId("table").filter({ hasText: `Table ${table.label}` });
  await row.getByRole("button", { name: `Message Table ${table.label}` }).click();
  await row.getByRole("button", { name: "Your food will be a little late" }).click();
  await expect(row.getByRole("status")).toContainText("Sent to Table");

  // ---- Every phone shows a banner, each in its Guest's language, signed by the Restaurant ----
  const ashasBanner = asha.getByRole("alert").filter({ hasText: "Your food will be a little late" });
  await expect(ashasBanner).toContainText("from the Restaurant");
  await expect(rafi.getByRole("alert").filter({ hasText: "আপনার খাবার আসতে একটু দেরি হবে" })).toContainText(
    "রেস্টুরেন্ট থেকে",
  );

  // ---- Or Staff's own words ----
  await row.getByLabel("Or write a message").fill("Your table's dessert is on the house");
  await row.getByRole("button", { name: "Send", exact: true }).click();
  await expect(asha.getByRole("alert").filter({ hasText: "Your table's dessert is on the house" })).toBeVisible();
  await asha.getByRole("button", { name: "Close message" }).click();
  await expect(asha.getByRole("alert").filter({ hasText: "from the Restaurant" })).toHaveCount(0);

  // ---- Both stay in the Order tab's timeline, and there is nothing to reply with ----
  await asha.getByRole("tab", { name: /Order/ }).click();
  const messages = asha.getByTestId("table-message");
  await expect(messages).toHaveCount(2);
  await expect(messages.nth(0)).toContainText("Your food will be a little late");
  await expect(messages.nth(1)).toContainText("Your table's dessert is on the house");
  await expect(messages.nth(1)).toContainText("from the Restaurant");
  await expect(asha.getByRole("textbox")).toHaveCount(0);
});
