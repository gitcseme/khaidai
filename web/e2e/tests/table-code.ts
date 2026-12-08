import { expect, request, type Page } from "@playwright/test";

// The demo Kitchen Staff member the API seeds in Development; every Role reads the Table Codes.
const KITCHEN_PHONE = "01700000007";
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

/** A Guest on the Table's page enters the Table Code Staff told them, and the phone joins the Table. */
export async function joinTable(guest: Page, tableKey: string) {
  await guest.getByLabel("Table Code").fill(await tableCode(tableKey));
  await guest.getByRole("button", { name: "Join Table" }).click();
  await expect(guest.getByRole("button", { name: "Join Table" })).toHaveCount(0);
}
