import { expect, test } from "@playwright/test";
import { STAFF_APP } from "./apps";
import { ADMIN_EMAIL, adminSignedIn } from "./people";

test("Khaidai Admin creates a Restaurant, and its Owner claims the account and signs in", async ({ browser }) => {
  test.setTimeout(150_000); // waiting for a fresh authenticator code can take half a minute, or a minute if another spec took it

  const slug = `e2e-${Date.now().toString(36)}`;
  const ownerPhone = `016${String(Math.floor(Math.random() * 100_000_000)).padStart(8, "0")}`;

  const admin = await adminSignedIn(browser, "/admin");
  await expect(admin.getByText(`Khaidai Admin · ${ADMIN_EMAIL}`)).toBeVisible();

  await admin.getByLabel("Name in English").fill("Moon Biryani");
  await admin.getByLabel("Name in Bangla").fill("মুন বিরিয়ানি");
  await admin.getByLabel(/Slug/).fill(slug);
  await admin.getByLabel("Owner's name").fill("Karim");
  await admin.getByLabel("Owner's mobile number").fill(ownerPhone);
  await admin.getByRole("button", { name: "Create Restaurant" }).click();
  await expect(admin.getByRole("status")).toContainText(`Created ${slug}`);

  const owner = await (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
  await owner.goto(`${STAFF_APP}/kitchen`);
  await owner.getByRole("button", { name: "New here? Choose your PIN" }).click();
  await owner.getByLabel("Phone number").fill(ownerPhone);
  await owner.getByLabel("New 4-digit PIN").fill("4821");
  await owner.getByRole("button", { name: "Save PIN and sign in" }).click();

  await expect(owner.getByText("Karim · Owner")).toBeVisible();
  await expect(owner.getByRole("heading", { name: "Kitchen" })).toBeVisible();
});
