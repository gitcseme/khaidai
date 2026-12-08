import { expect, request, type Page } from "@playwright/test";

// The demo Staff the API seeds in Development: every Role reads the Table Codes; the Manager adds Tables.
const KITCHEN_PHONE = "01700000007";
const MANAGER_PHONE = "01700000001";
const PIN = "1234";

/** A Table's current Table Code, as a Staff member reads it on the Tables screen to tell the Guests. */
export async function tableCode(tableKey: string): Promise<string> {
  const staff = await request.newContext({ baseURL: "http://localhost:5080" });

  try {
    const signedIn = await staff.post("/api/staff/sign-in", { data: { phone: KITCHEN_PHONE, pin: PIN } });
    if (!signedIn.ok()) {
      throw new Error(`The demo Kitchen Staff member couldn't sign in (${signedIn.status()}).`);
    }

    const tables = (await (await staff.get("/api/staff/tables")).json()) as { key: string; code: string }[];
    const table = tables.find((t) => t.key === tableKey);
    if (!table) {
      throw new Error(`There is no Table with key ${tableKey}.`);
    }

    return table.code;
  } finally {
    await staff.dispose();
  }
}

/**
 * A new Table at the demo Restaurant, added by the demo Manager: a fresh visit, so no other run's Rounds or Carts
 * are on it.
 */
export async function newTable(): Promise<{ key: string; label: string }> {
  const manager = await request.newContext({ baseURL: "http://localhost:5080" });

  try {
    const signedIn = await manager.post("/api/staff/sign-in", { data: { phone: MANAGER_PHONE, pin: PIN } });
    if (!signedIn.ok()) {
      throw new Error(`The demo Manager couldn't sign in (${signedIn.status()}).`);
    }

    const label = `E2E ${Math.random().toString(36).slice(2, 8)}`;
    const added = await manager.post("/api/staff/tables", { data: { label } });
    if (!added.ok()) {
      throw new Error(`The demo Manager couldn't add a Table (${added.status()}).`);
    }

    return { key: ((await added.json()) as { key: string }).key, label };
  } finally {
    await manager.dispose();
  }
}

/**
 * A Guest on the Table's page enters their name and the Table Code Staff told them, and the phone joins the Table.
 */
export async function joinTable(guest: Page, tableKey: string, name = "Asha") {
  await guest.getByLabel("Your name").fill(name);
  await guest.getByLabel("Table Code").fill(await tableCode(tableKey));
  await guest.getByRole("button", { name: "Join Table" }).click();
  await expect(guest.getByRole("button", { name: "Join Table" })).toHaveCount(0);
}
