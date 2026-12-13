import { request, type APIRequestContext } from "@playwright/test";
import { API } from "./apps";
import { KITCHEN, MANAGER, PIN, type DemoStaff } from "./people";

// Setting the scene over the API, as a demo Staff member's screens would, so a spec's story starts where it matters.

/** An API client signed in as this demo Staff member. Dispose of it when done; `asStaff` does that for you. */
export async function staffApi(staff: DemoStaff): Promise<APIRequestContext> {
  const api = await request.newContext({ baseURL: API });
  const signedIn = await api.post("/api/staff/sign-in", { data: { phone: staff.phone, pin: PIN } });
  if (!signedIn.ok()) {
    await api.dispose();
    throw new Error(`${staff.name} couldn't sign in (${signedIn.status()}).`);
  }

  return api;
}

/** Does `work` over the API signed in as this demo Staff member. */
export async function asStaff<T>(staff: DemoStaff, work: (api: APIRequestContext) => Promise<T>): Promise<T> {
  const api = await staffApi(staff);

  try {
    return await work(api);
  } finally {
    await api.dispose();
  }
}

/** A Table's current Table Code, as a Staff member reads it on the Tables screen to tell the Guests. */
export async function tableCode(tableKey: string): Promise<string> {
  // Every Role reads the Table Codes.
  return asStaff(KITCHEN, async (kitchen) => {
    const tables = (await (await kitchen.get("/api/staff/tables")).json()) as { key: string; code: string }[];
    const table = tables.find((t) => t.key === tableKey);
    if (!table) {
      throw new Error(`There is no Table with key ${tableKey}.`);
    }

    return table.code;
  });
}

/**
 * A new Table at the demo Restaurant, added by the demo Manager: a fresh visit, so no other run's Rounds or Carts
 * are on it.
 */
export async function newTable(): Promise<{ key: string; label: string }> {
  return asStaff(MANAGER, async (manager) => {
    const label = `E2E ${Math.random().toString(36).slice(2, 8)}`;
    const added = await manager.post("/api/staff/tables", { data: { label } });
    if (!added.ok()) {
      throw new Error(`The demo Manager couldn't add a Table (${added.status()}).`);
    }

    return { key: ((await added.json()) as { key: string }).key, label };
  });
}
