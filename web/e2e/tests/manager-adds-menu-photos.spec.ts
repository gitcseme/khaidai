import { expect, test, type Locator, type Page } from "@playwright/test";
import { GUEST_APP } from "./apps";
import { adminSignedIn, staffSignedIn } from "./people";

// The demo Restaurant the API seeds in Development, and its Manager.
const DEMO_SLUG = "star-kabab";
const MANAGER_PHONE = "01700000001";

test("Khaidai Admin limits the photos, a Manager adds them from the phone, and Guests see thumbnails and a gallery", async ({
  browser,
}) => {
  test.setTimeout(180_000); // a fresh authenticator code (or the next, if another spec took it), and the worker making the photos' sizes

  // The demo Restaurant's Menu stays between runs, so this run's names are its own.
  const run = Math.random().toString(36).slice(2, 7);
  const category = `Kebabs ${run}`;
  const kebab = `Seekh Kebab ${run}`;
  const lassi = `Mango Lassi ${run}`;

  const admin = await adminSignedIn(browser, `/admin/restaurants/${DEMO_SLUG}/menu`);
  await admin.getByLabel("Photos per Menu Item").fill("2");
  await admin.getByRole("button", { name: "Save media limits" }).click();
  await expect(admin.getByRole("status")).toHaveText("Saved. Menu Items keep the photos and videos they have.");

  const manager = await staffSignedIn(browser, "/menu", MANAGER_PHONE);
  await manager.getByLabel("Category name in English").fill(category);
  await manager.getByLabel("Colour 3").check(); // #1971c2
  await manager.getByRole("button", { name: "Add Category" }).click();
  const panel = manager.getByTestId("category").filter({ hasText: category });
  for (const [name, price] of [
    [kebab, "180"],
    [lassi, "90"],
  ]) {
    await panel.getByRole("button", { name: `+ Add a Menu Item to ${category}` }).click();
    await panel.getByLabel("Name in English").fill(name);
    await panel.getByLabel("Price (taka)").fill(price);
    await panel.getByRole("button", { name: "Add Menu Item" }).click();
    await expect(panel.getByTestId("editor-item").filter({ hasText: name })).toBeVisible();
  }

  // From the phone's camera or gallery: a photo larger than the Menu needs, and not yet 4:3.
  await panel.getByTestId("editor-item").filter({ hasText: kebab }).getByRole("button", { name: "Edit" }).click();
  const photos = panel.getByRole("group", { name: /^Photos/ });
  await expect(photos).toContainText("0 of 2");
  await photos.getByLabel("Add a photo").setInputFiles(await cameraPhoto(manager, 2000, 1000, "#c2410c"));
  await expect(photos.getByRole("img", { name: `Photo 1 of ${kebab}` })).toBeVisible({ timeout: 30_000 });
  await photos.getByLabel("Add a photo").setInputFiles(await cameraPhoto(manager, 1200, 1600, "#15803d"));
  await expect(photos.getByRole("img", { name: `Photo 2 of ${kebab}` })).toBeVisible({ timeout: 30_000 });
  await expect(photos).toContainText("2 of 2");
  await expect(photos.getByLabel("Add a photo")).toHaveCount(0);

  const guest = await (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
  await guest.goto(`${GUEST_APP}/t/demo-7`);

  // Thumbnails load as their rows scroll near, so the first screen stays small.
  const kebabRow = guest.getByTestId("menu-item").filter({ hasText: kebab });
  await kebabRow.scrollIntoViewIfNeeded();
  await expect(kebabRow.getByTestId("thumbnail")).toHaveJSProperty("naturalWidth", 320);
  const initials = guest.getByTestId("menu-item").filter({ hasText: lassi }).getByTestId("initials");
  await expect(initials).toHaveText("ML");
  await expect(initials).toHaveCSS("background-color", "rgb(25, 113, 194)"); // the Category's colour

  await kebabRow.getByRole("button", { name: new RegExp(kebab) }).first().click();
  const gallery = guest.getByRole("region", { name: "Photos" });
  const [first, second] = [1, 2].map((n) => gallery.getByRole("img", { name: `${kebab}, photo ${n} of 2` }));
  await expect(first).toHaveJSProperty("naturalWidth", 960);
  await expect(first).toBeInViewport({ ratio: 0.9 });

  await swipeLeft(gallery);
  await expect(second).toBeInViewport({ ratio: 0.9 });
  await expect(second).toHaveJSProperty("naturalWidth", 960);
});

/** A photo as a phone's camera takes it: a JPEG of this size, a plate of colour with a few shapes on it. */
async function cameraPhoto(page: Page, width: number, height: number, colour: string) {
  const bytes = await page.evaluate(
    async ({ width, height, colour }) => {
      const canvas = document.createElement("canvas");
      canvas.width = width;
      canvas.height = height;
      const draw = canvas.getContext("2d")!;
      draw.fillStyle = colour;
      draw.fillRect(0, 0, width, height);
      draw.fillStyle = "#fef3c7";
      for (let i = 1; i <= 5; i++) {
        draw.beginPath();
        draw.arc((width * i) / 6, height / 2, Math.min(width, height) / 8, 0, 2 * Math.PI);
        draw.fill();
      }
      const blob = await new Promise<Blob>((resolve) => canvas.toBlob((b) => resolve(b!), "image/jpeg", 0.9));

      return Array.from(new Uint8Array(await blob.arrayBuffer()));
    },
    { width, height, colour },
  );

  return { name: "dish.jpg", mimeType: "image/jpeg", buffer: Buffer.from(bytes) };
}

/** A finger swiping the gallery one photo along. */
async function swipeLeft(gallery: Locator) {
  await gallery.evaluate((element) => element.scrollBy({ left: element.clientWidth, behavior: "instant" }));
}
