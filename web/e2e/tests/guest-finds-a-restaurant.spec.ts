import { expect, test } from "@playwright/test";
import { GUEST_APP, STAFF_APP } from "./apps";
import { adminSignedIn } from "./people";

test("a Guest finds a live Restaurant by its Bangla name in its Area, until its Owner takes it out of the finder", async ({
  browser,
}) => {
  test.setTimeout(180_000); // waiting for a fresh authenticator code can take half a minute, or a minute if another spec took it

  const run = Date.now().toString(36);
  const slug = `e2e-find-${run}`;
  const area = `Banani ${run}`;
  const ownerPhone = `017${String(Math.floor(Math.random() * 100_000_000)).padStart(8, "0")}`;

  // ---- Khaidai Admin adds an Area of this run's own and creates the Restaurant ----
  const admin = await adminSignedIn(browser, "/admin");
  await admin.getByLabel("City in English").fill("Dhaka");
  await admin.getByLabel("City in Bangla").fill("ঢাকা");
  await admin.getByLabel("Area in English").fill(area);
  await admin.getByLabel("Area in Bangla").fill("বনানী");
  await admin.getByRole("button", { name: "Add Area" }).click();
  await expect(admin.getByRole("button", { name: `Remove Dhaka › ${area}` })).toBeVisible();

  await admin.getByLabel("Name in English").fill("Sea Shell");
  await admin.getByLabel("Name in Bangla").fill("সী শেল");
  await admin.getByLabel(/Slug/).fill(slug);
  await admin.getByLabel("Owner's name").fill("Rahim");
  await admin.getByLabel("Owner's mobile number").fill(ownerPhone);
  await admin.getByRole("button", { name: "Create Restaurant" }).click();
  await expect(admin.getByRole("status")).toContainText(`Created ${slug}`);

  // ---- The Owner puts it in the Area and goes live ----
  const owner = await (await browser.newContext({ viewport: { width: 1024, height: 768 } })).newPage();
  await owner.goto(`${STAFF_APP}/settings`);
  await owner.getByRole("button", { name: "New here? Choose your PIN" }).click();
  await owner.getByLabel("Phone number").fill(ownerPhone);
  await owner.getByLabel("New 4-digit PIN").fill("4821");
  await owner.getByRole("button", { name: "Save PIN and sign in" }).click();
  await expect(owner.getByText("Rahim · Owner")).toBeVisible();

  await owner.goto(`${STAFF_APP}/settings`);
  await owner.getByRole("combobox", { name: /^Area/ }).selectOption({ label: `Dhaka › ${area}` });
  await owner.getByRole("button", { name: "Save profile" }).click();
  await expect(owner.getByText("Profile saved")).toBeVisible();
  await owner.getByRole("button", { name: "Go live" }).click();
  await expect(owner.getByText("Live: Guests open the Menu from the QR codes and the public link.")).toBeVisible();
  await expect(owner.getByRole("checkbox", { name: "Listed in the finder" })).toBeChecked();

  // ---- At home, a Guest picks the Area, searches by the Bangla name and opens the Restaurant ----
  const guest = await (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
  await guest.goto(GUEST_APP);
  await expect(guest.getByRole("heading", { name: "Find a Restaurant" })).toBeVisible();
  const chips = guest.getByRole("navigation", { name: "Areas" }).getByRole("link");
  await expect(chips.first()).toHaveText("All areas");
  await expect(chips.first()).toHaveAttribute("aria-current", "page");

  await chips.filter({ hasText: area }).click();
  await expect(chips.filter({ hasText: area })).toHaveAttribute("aria-current", "page");
  const results = guest.getByTestId("finder-result");
  await expect(results).toHaveCount(1);

  await guest.getByRole("searchbox", { name: "Search Restaurants by name" }).fill("শেল");
  await guest.getByRole("button", { name: "Search" }).click();
  await expect(guest).toHaveURL(/q=/);
  const seaShell = results.filter({ hasText: "Sea Shell" });
  await expect(seaShell).toHaveCount(1);
  await expect(seaShell).toContainText("সী শেল");
  await expect(seaShell).toContainText(`Dhaka › ${area}`);

  await seaShell.click();
  await expect(guest).toHaveURL(new RegExp(`/r/${slug}$`));
  await expect(guest.getByRole("heading", { name: "Sea Shell" })).toBeVisible();

  // ---- The Owner takes it out of the finder: the Guest's search no longer finds it ----
  const listed = owner.getByRole("checkbox", { name: "Listed in the finder" });
  await listed.click(); // saved, then shown unchecked
  await expect(listed).not.toBeChecked();
  await expect(owner.getByText("Not in the finder: Guests open it only from its QR codes and public link.")).toBeVisible();

  await guest.goBack();
  await guest.reload();
  await expect(guest.getByText("No Restaurants match.")).toBeVisible();
  await expect(results).toHaveCount(0);
});
