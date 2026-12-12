import { expect, test, type Browser } from "@playwright/test";
import { GUEST_APP } from "./apps";

const DISH = "Kacchi Biryani";

async function phone(browser: Browser) {
  return (await browser.newContext({ viewport: { width: 360, height: 740 }, isMobile: true })).newPage();
}

test("a Guest starts a Plan from the public page and shares it, and a friend joins and picks along live", async ({
  browser,
}) => {
  const planName = `Friday dinner ${Date.now().toString(36)}`;

  // ---- Asha, at home, taps "+ Plan" on the demo Restaurant's public page ----
  const asha = await phone(browser);
  await asha.goto(`${GUEST_APP}/r/star-kabab`);
  await expect(asha.getByText("Planning from a distance · nothing is sent to the kitchen")).toBeVisible();
  await asha.getByRole("button", { name: `Plan ${DISH}` }).first().click();

  const start = asha.getByRole("dialog", { name: "Start a Plan" });
  await expect(start.getByLabel("Plan name")).toHaveValue(/ at Star Kabab$/);
  await start.getByLabel("Plan name").fill(planName);
  await start.getByLabel(/Your name/).fill("Asha");
  await start.getByRole("button", { name: `Start Plan and add ${DISH}` }).click();

  // ---- The share sheet opens at once: the Plan URL, its Plan Code large, and the ways to share it ----
  const share = asha.getByRole("dialog", { name: `Share “${planName}”` });
  await expect(share.getByText(/Anyone with the link can add picks until/)).toBeVisible();
  const planUrl = (await share.getByTestId("plan-url").textContent())!;
  expect(planUrl).toMatch(/\/p\/[A-Za-z0-9_-]{22}$/);
  await expect(share.getByTestId("plan-code")).toHaveText(/^[A-HJ-NP-Z2-9]{6}$/);
  const code = (await share.getByTestId("plan-code").textContent())!;
  await expect(share.getByRole("link", { name: "WhatsApp" })).toHaveAttribute("href", /^https:\/\/wa\.me\//);
  await expect(share.getByRole("link", { name: "Messenger" })).toBeVisible();
  await expect(share.getByRole("button", { name: "Copy link" })).toBeVisible();
  await share.getByRole("button", { name: "Close" }).click();

  // ---- The Plan tab: its name, Restaurant, people, Plan Code and until when it lasts, and Asha's pick ----
  await expect(asha.getByRole("heading", { name: planName, level: 2 })).toBeVisible();
  await expect(asha.getByText("Star Kabab · 1 person")).toBeVisible();
  await expect(asha.getByText(new RegExp(`Available until .+ · changes save themselves · Plan Code ${code}`))).toBeVisible();
  const ashasOwn = asha.getByTestId("plan-person").first();
  await expect(ashasOwn).toContainText("You");
  await expect(ashasOwn).toContainText(`1× ${DISH}`);

  // ---- Rafi opens the link: he sees who is picking, gives his name and lands on the Plan tab ----
  const rafi = await phone(browser);
  await rafi.goto(planUrl.replace(/^https?:\/\/[^/]+/, GUEST_APP));
  const join = rafi.getByRole("dialog", { name: `Join “${planName}”` });
  await expect(join.getByText("Asha is picking at Star Kabab. Everyone sees everyone's picks.")).toBeVisible();
  await join.getByLabel("Your name").fill("Rafi");
  await join.getByRole("button", { name: "Join Plan" }).click();
  await expect(join).toHaveCount(0);
  await expect(rafi.getByRole("tab", { name: /Plan/ })).toHaveAttribute("aria-selected", "true");

  // His section comes first; Asha's has "+ Me too" and "Copy all to mine".
  const ashasForRafi = rafi.getByTestId("plan-person").filter({ hasText: "Asha" });
  await expect(rafi.getByTestId("plan-person").first()).toContainText("Nothing picked yet.");
  await expect(ashasForRafi.getByRole("button", { name: "Copy all to mine" })).toBeVisible();
  await ashasForRafi.getByRole("button", { name: `Me too: ${DISH} (Asha)` }).click();
  await expect(rafi.getByTestId("plan-person").first()).toContainText(`1× ${DISH}`);

  // ---- Asha sees Rafi's pick live, and one Estimated Bill for the whole Plan ----
  const rafisForAsha = asha.getByTestId("plan-person").filter({ hasText: "Rafi" });
  await expect(rafisForAsha).toContainText(`1× ${DISH}`);
  await expect(asha.getByText("Star Kabab · 2 people")).toBeVisible();
  const estimate = asha.getByTestId("estimated-bill");
  await expect(estimate).toContainText("today's prices");
  await expect(estimate.getByTestId("bill-sum").filter({ hasText: "Estimated total" })).toBeVisible();

  // ---- On Rafi's Menu, the dish says Asha picked it; his "+ Plan" adds one more of his own ----
  await rafi.getByRole("tab", { name: "Menu" }).click();
  const row = rafi.getByTestId("menu-item").filter({ hasText: DISH }).first();
  await expect(row).toContainText("Asha picked this");
  // Two quick taps both count, though the first is still saving.
  await row.getByRole("button", { name: `Add one more ${DISH}` }).click();
  await row.getByRole("button", { name: `Add one more ${DISH}` }).click();
  await expect(rafi.getByRole("button", { name: "Plan · 4 items · 2 people ›" })).toBeVisible();
  await expect(rafisForAsha).toContainText(`3× ${DISH}`);

  // ---- Back on the public page, Asha's "+ Plan" adds to her Plan there instead of starting another ----
  await asha.goto(`${GUEST_APP}/r/star-kabab`);
  await expect(asha.getByRole("link", { name: `Your Plan: ${planName} ›` })).toBeVisible();
  await asha.getByRole("button", { name: `Plan ${DISH}` }).first().click();
  await expect(asha).toHaveURL(planUrl.replace(/^https?:\/\/[^/]+/, GUEST_APP));
  await expect(asha.getByTestId("plan-person").first()).toContainText(`2× ${DISH}`);
});
