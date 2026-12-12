import { expect, test } from "@playwright/test";
import { ADMIN_EMAIL, adminSignedIn, choosePinAndSignIn, newPhone } from "./people";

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

  const owner = await newPhone(browser);
  await choosePinAndSignIn(owner, "/kitchen", ownerPhone);

  await expect(owner.getByText("Karim · Owner")).toBeVisible();
  await expect(owner.getByRole("heading", { name: "Kitchen" })).toBeVisible();
});
