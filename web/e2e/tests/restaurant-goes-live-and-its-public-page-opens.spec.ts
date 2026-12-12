import { expect, test } from "@playwright/test";
import { GUEST_APP, STAFF_APP } from "./apps";
import { adminSignedIn } from "./people";

test("an Owner sets up the profile and goes live, and Guests find the public page with its Menu", async ({ browser }) => {
  test.setTimeout(180_000); // waiting for a fresh authenticator code can take half a minute, or a minute if another spec took it

  const run = Date.now().toString(36);
  const slug = `e2e-live-${run}`;
  const city = `Dhaka ${run}`;
  const ownerPhone = `017${String(Math.floor(Math.random() * 100_000_000)).padStart(8, "0")}`;

  // ---- Khaidai Admin adds an Area and creates the Restaurant ----
  const admin = await adminSignedIn(browser, "/admin");
  await admin.getByLabel("City in English").fill(city);
  await admin.getByLabel("City in Bangla").fill("ঢাকা");
  await admin.getByLabel("Area in English").fill("Dhanmondi");
  await admin.getByLabel("Area in Bangla").fill("ধানমন্ডি");
  await admin.getByRole("button", { name: "Add Area" }).click();
  await expect(admin.getByRole("button", { name: `Remove ${city} › Dhanmondi` })).toBeVisible();

  await admin.getByLabel("Name in English").fill("Moon Biryani");
  await admin.getByLabel("Name in Bangla").fill("মুন বিরিয়ানি");
  await admin.getByLabel(/Slug/).fill(slug);
  await admin.getByLabel("Owner's name").fill("Karim");
  await admin.getByLabel("Owner's mobile number").fill(ownerPhone);
  await admin.getByRole("button", { name: "Create Restaurant" }).click();
  await expect(admin.getByRole("status")).toContainText(`Created ${slug}`);

  // ---- Before Go live, the public link says "Opening soon" ----
  const guest = await (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
  await guest.goto(`${GUEST_APP}/r/${slug}`);
  await expect(guest.getByRole("heading", { name: "Opening soon" })).toBeVisible();

  // ---- The Owner claims the account, adds a dish and fills in the profile ----
  const owner = await (await browser.newContext({ viewport: { width: 1024, height: 768 } })).newPage();
  await owner.goto(`${STAFF_APP}/kitchen`);
  await owner.getByRole("button", { name: "New here? Choose your PIN" }).click();
  await owner.getByLabel("Phone number").fill(ownerPhone);
  await owner.getByLabel("New 4-digit PIN").fill("4821");
  await owner.getByRole("button", { name: "Save PIN and sign in" }).click();
  await expect(owner.getByText("Karim · Owner")).toBeVisible();

  await owner.goto(`${STAFF_APP}/menu`);
  await owner.getByLabel("Category name in English").fill("Biryani");
  await owner.getByRole("button", { name: "Add Category" }).click();
  const panel = owner.getByTestId("category").filter({ hasText: "Biryani" });
  await panel.getByRole("button", { name: "+ Add a Menu Item to Biryani" }).click();
  await panel.getByLabel("Name in English").fill("Kacchi Biryani");
  await panel.getByLabel("Price (taka)").fill("420");
  await panel.getByRole("button", { name: "Add Menu Item" }).click();
  await expect(panel.getByTestId("editor-item").filter({ hasText: "Kacchi Biryani" })).toBeVisible();

  await owner.goto(`${STAFF_APP}/settings`);
  await expect(owner.getByText('Not live yet: the QR codes and the public link say "Opening soon".')).toBeVisible();
  await owner.getByRole("combobox", { name: /^Area/ }).selectOption({ label: `${city} › Dhanmondi` });
  await owner.getByLabel("Address").fill("House 12, Road 5");
  await owner.getByLabel("Phone number Guests call").fill("01711-000000");
  await owner.getByLabel("Opening hours").fill("Every day 11:00–23:00");
  await owner.getByRole("button", { name: "Save profile" }).click();
  await expect(owner.getByText("Profile saved")).toBeVisible();

  await owner.getByRole("button", { name: "Go live" }).click();
  await expect(owner.getByText("Live: Guests open the Menu from the QR codes and the public link.")).toBeVisible();

  // ---- The public page: the profile, then the Menu from a distance, to plan from but never to order ----
  await guest.reload();
  await expect(guest.getByRole("heading", { name: "Moon Biryani" })).toBeVisible();
  await expect(guest.getByText("মুন বিরিয়ানি", { exact: true })).toBeVisible();
  await expect(guest.getByText(`${city} › Dhanmondi · House 12, Road 5`)).toBeVisible();
  await expect(guest.getByText("Every day 11:00–23:00")).toBeVisible();
  await expect(guest.getByRole("link", { name: "Call 01711-000000" })).toHaveAttribute("href", "tel:01711000000");
  await expect(guest.getByText("Planning from a distance · nothing is sent to the kitchen")).toBeVisible();

  const kacchi = guest.getByTestId("menu-item").filter({ hasText: "Kacchi Biryani" });
  await expect(kacchi).toContainText("৳420");
  // From a distance a dish is planned, never added to a Cart.
  await expect(guest.getByRole("button", { name: /Add/ })).toHaveCount(0);
  await expect(kacchi.getByRole("button", { name: "Plan Kacchi Biryani" })).toBeVisible();

  await kacchi.getByRole("button", { name: /^Kacchi Biryani/ }).click();
  await expect(guest.getByRole("heading", { name: "Kacchi Biryani" })).toBeVisible();
  await expect(guest.getByRole("button", { name: /Add to Cart/ })).toHaveCount(0);

  // ---- A link preview, such as Facebook's, reads the Restaurant from the head of the page's own HTML ----
  const preview = await guest.request.get(`${GUEST_APP}/r/${slug}`, {
    headers: { "User-Agent": "facebookexternalhit/1.1" },
  });
  const head = (await preview.text()).split("</head>")[0];
  expect(head).toContain('<meta property="og:title" content="Moon Biryani · মুন বিরিয়ানি"/>');
  expect(head).toContain(`<meta property="og:description" content="${city} › Dhanmondi · House 12, Road 5.`);
});
