import { expect, test } from "@playwright/test";
import path from "node:path";
import { GUEST_APP } from "./apps";
import { adminSignedIn, MANAGER, newPhone, staffSignedIn } from "./people";

// The demo Restaurant the API seeds in Development.
const DEMO_SLUG = "star-kabab";

/** A 20-second clip, as a phone films it: H.264 and AAC in MP4, a keyframe every second. */
const LONG_CLIP = path.join(__dirname, "fixtures", "dish-20s.mp4");

test("Khaidai Admin allows video, a Manager trims one to 15 s and picks its poster, and Guests tap to play it muted", async ({
  browser,
}) => {
  // A fresh authenticator code, the trimmer's first download, and the worker transcoding and deleting the original.
  test.setTimeout(330_000);

  // The demo Restaurant's Menu stays between runs, so this run's names are its own.
  const run = Math.random().toString(36).slice(2, 7);
  const category = `Grill ${run}`;
  const kebab = `Shami Kebab ${run}`;
  const lassi = `Sweet Lassi ${run}`;

  const admin = await adminSignedIn(browser, `/admin/restaurants/${DEMO_SLUG}/menu`);
  await admin.getByLabel("Video allowed, one per Menu Item").check();
  await admin.getByRole("button", { name: "Save media limits" }).click();
  await expect(admin.getByRole("status")).toHaveText("Saved. Menu Items keep the photos and videos they have.");

  const manager = await staffSignedIn(browser, "/menu", MANAGER);
  await manager.getByLabel("Category name in English").fill(category);
  await manager.getByRole("button", { name: "Add Category" }).click();
  const panel = manager.getByTestId("category").filter({ hasText: category });
  for (const [name, price] of [
    [kebab, "160"],
    [lassi, "80"],
  ]) {
    await panel.getByRole("button", { name: `+ Add a Menu Item to ${category}` }).click();
    await panel.getByLabel("Name in English").fill(name);
    await panel.getByLabel("Price (taka)").fill(price);
    await panel.getByRole("button", { name: "Add Menu Item" }).click();
    await expect(panel.getByTestId("editor-item").filter({ hasText: name })).toBeVisible();
  }

  await panel.getByTestId("editor-item").filter({ hasText: kebab }).getByRole("button", { name: "Edit" }).click();
  const video = panel.getByRole("group", { name: /^Video/ });

  await video.getByRole("button", { name: "Filming tips" }).click();
  const tips = manager.getByRole("dialog", { name: "Filming tips" });
  await expect(tips).toContainText("Hold the phone sideways");
  await tips.getByRole("button", { name: "Got it" }).click();
  await expect(tips).toBeHidden();

  // Longer than 15 seconds: the Manager picks which 15 to keep, and the browser cuts them out before sending.
  await video.getByLabel("Add a video").setInputFiles(LONG_CLIP);
  await expect(video).toContainText("This video is 20 s. Pick the 15 seconds to keep.");
  await video.getByLabel("Start at (seconds)").fill("3");
  await expect(video).toContainText("Keeps 3 s to 18 s");
  await video.getByRole("button", { name: "Trim to 15 seconds and send" }).click();

  const preview = video.getByLabel(`Video of ${kebab}`);
  await expect(preview).toBeVisible({ timeout: 120_000 });
  await expect(video).toContainText(/15(\.\d)? s · poster at 1 s/);
  const firstPoster = await preview.getAttribute("poster");
  expect(firstPoster).toBeTruthy();

  // Within a minute or so the worker deletes the upload, kept next to the poster until then, whatever its format.
  const poster = new URL(firstPoster!, manager.url());
  for (const extension of ["mp4", "mov", "webm"]) {
    const original = new URL(`original.${extension}`, poster).href;
    await expect.poll(async () => (await manager.request.get(original)).status(), { timeout: 90_000 }).toBe(404);
  }
  expect((await manager.request.get(poster.href)).status()).toBe(200);

  // Paused at the best moment, that moment becomes the poster.
  await preview.evaluate(async (element: HTMLVideoElement) => {
    element.currentTime = 6;
    await new Promise((seeked) => element.addEventListener("seeked", seeked, { once: true }));
  });
  await video.getByRole("button", { name: "Use this moment as the poster" }).click();
  await expect(video).toContainText("poster at 6 s");
  await expect(video).not.toContainText("making the new poster", { timeout: 60_000 });
  await expect(preview).not.toHaveAttribute("poster", firstPoster!);

  const guest = await newPhone(browser);
  await guest.goto(`${GUEST_APP}/t/demo-7`);

  const kebabRow = guest.getByTestId("menu-item").filter({ hasText: kebab });
  await kebabRow.scrollIntoViewIfNeeded();
  await expect(kebabRow.getByRole("img", { name: "Has a video" })).toBeVisible();
  await expect(guest.getByTestId("menu-item").filter({ hasText: lassi }).getByRole("img", { name: "Has a video" })).toHaveCount(0);

  await kebabRow.getByRole("button", { name: new RegExp(kebab) }).first().click();
  const gallery = guest.getByRole("region", { name: "Video and photos" });
  const player = gallery.getByLabel(`Video of ${kebab}`);
  await expect(player).toBeInViewport({ ratio: 0.9 });

  // Before the tap: nothing downloads and nothing plays, and the Guest sees the length and about how much it costs.
  await expect(player).toHaveAttribute("preload", "none");
  await expect(player).toHaveJSProperty("autoplay", false);
  await expect(player).toHaveJSProperty("paused", true);
  await expect(player).toHaveJSProperty("readyState", 0);
  const play = gallery.getByRole("button", { name: /^Play the video, 0:15, about \d+ KB$/ });
  await expect(play).toContainText(/0:15 · ~\d+ KB/);

  await play.click();
  await expect(player).toHaveJSProperty("muted", true);
  await expect(player).toHaveJSProperty("paused", false);
  await expect(player).toHaveJSProperty("controls", true);
});
