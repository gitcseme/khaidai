// The one TypeScript client both apps use to talk to the Khaidai API.
// Money is always in poisha (1 taka = 100 poisha).

export type MenuItem = {
  id: string;
  nameEn: string;
  nameBn: string | null;
  pricePoisha: number;
};

export type TableMenu = {
  restaurant: string;
  table: string;
  items: MenuItem[];
};

export type LineRequest = {
  menuItemId: string;
  quantity: number;
};

export type RoundSent = {
  roundId: string;
  orderId: string;
};

export type KitchenLine = {
  name: string;
  quantity: number;
  unitPricePoisha: number;
};

export type KitchenRound = {
  id: string;
  orderId: string;
  table: string;
  sentAt: string;
  lines: KitchenLine[];
};

export const LIVE_HUB_PATH = "/hubs/live";

const DEVICE_KEY = "kd_device";
const DEVICE_HEADER = "X-Device-Token";

export class ApiError extends Error {
  constructor(
    public status: number,
    message: string,
  ) {
    super(message);
  }
}

async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers);

  const mirrored = typeof localStorage === "undefined" ? null : localStorage.getItem(DEVICE_KEY);
  if (mirrored) {
    headers.set(DEVICE_HEADER, mirrored);
  }

  if (init.body) {
    headers.set("Content-Type", "application/json");
  }

  const response = await fetch(path, { ...init, headers, credentials: "same-origin" });
  if (!response.ok) {
    throw new ApiError(response.status, `${init.method ?? "GET"} ${path} failed with ${response.status}`);
  }

  return (await response.json()) as T;
}

/**
 * The device token lives in an httpOnly cookie; we mirror it in local storage so the
 * server can restore it if the browser drops the cookie.
 */
export async function mirrorDeviceToken(): Promise<string> {
  const { token } = await request<{ token: string }>("/api/device");
  localStorage.setItem(DEVICE_KEY, token);

  return token;
}

export const tableMenuPath = (tableKey: string) => `/api/tables/${encodeURIComponent(tableKey)}/menu`;

export const getTableMenu = (tableKey: string) => request<TableMenu>(tableMenuPath(tableKey));

/** `roundId` comes from the phone, so resending after a dropped connection never duplicates the Round. */
export const sendRound = (tableKey: string, roundId: string, lines: LineRequest[]) =>
  request<RoundSent>(`/api/tables/${encodeURIComponent(tableKey)}/rounds`, {
    method: "POST",
    body: JSON.stringify({ id: roundId, lines }),
  });

export const getKitchenRounds = (restaurantSlug: string) =>
  request<KitchenRound[]>(`/api/restaurants/${encodeURIComponent(restaurantSlug)}/kitchen/rounds`);

export function formatTaka(poisha: number): string {
  const taka = (poisha / 100).toLocaleString("en-IN", {
    minimumFractionDigits: poisha % 100 ? 2 : 0,
    maximumFractionDigits: 2,
  });

  return `৳${taka}`;
}
