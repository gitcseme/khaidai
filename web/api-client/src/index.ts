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

export type StaffRole = "Kitchen" | "Waiter" | "Cashier" | "Manager" | "Owner";

/** The Staff member signed in on this device. */
export type StaffMe = {
  name: string;
  restaurantSlug: string;
  roles: StaffRole[];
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
  const text = await response.text();

  if (!response.ok) {
    const fallback = `${init.method ?? "GET"} ${path} failed with ${response.status}`;
    throw new ApiError(response.status, problemDetail(text) ?? fallback);
  }

  return (text ? JSON.parse(text) : undefined) as T;
}

/** Problem details carry a message meant for the person using the app. */
function problemDetail(body: string): string | undefined {
  try {
    return (JSON.parse(body) as { detail?: string }).detail;
  } catch {
    return undefined;
  }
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

/** The Kitchen queue of the signed-in Staff member's own Restaurant. */
export const getKitchenRounds = () => request<KitchenRound[]>("/api/kitchen/rounds");

// ---- Staff sign-in: phone number + 4-digit PIN, a server-side session in an httpOnly cookie ----

const post = (path: string, body?: unknown) =>
  request<void>(path, { method: "POST", body: body === undefined ? undefined : JSON.stringify(body) });

export const signIn = (phone: string, pin: string) => post("/api/staff/sign-in", { phone, pin });

/** A new or cleared account (within 24 hours) chooses its PIN, which also signs in. */
export const choosePin = (phone: string, pin: string) => post("/api/staff/choose-pin", { phone, pin });

/** Entering the PIN again before a sensitive action; it counts for about 2 minutes on this device. */
export const stepUp = (pin: string) => post("/api/staff/step-up", { pin });

export const signOut = () => post("/api/staff/sign-out");

/** Who is signed in on this device, or null when nobody is. */
export const getStaffMe = () => orNullWhen(401, () => request<StaffMe>("/api/staff/me"));

// ---- The Team screen: Managers and Owners run their Restaurant's Staff ----

export type PinState = "Chosen" | "Waiting" | "Expired";

export type TeamMember = {
  id: string;
  name: string;
  phone: string;
  roles: StaffRole[];
  active: boolean;
  /** "Waiting": the PIN is to be chosen until claimableUntil; "Expired": it has to be cleared again. */
  pin: PinState;
  claimableUntil: string | null;
  /** Locked out after wrong PINs until then. */
  lockedUntil: string | null;
  /** Locked out after 3 lockouts in a row, until someone clears the PIN. */
  lockedUntilPinCleared: boolean;
};

const TEAM_PATH = "/api/staff/team";

export const getTeam = () => request<TeamMember[]>(TEAM_PATH);

/** Adds a Staff member, who then chooses a PIN within 24 hours. */
export const addStaff = (name: string, phone: string, roles: StaffRole[]) =>
  request<TeamMember>(TEAM_PATH, { method: "POST", body: JSON.stringify({ name, phone, roles }) });

export const changeRoles = (id: string, roles: StaffRole[]) =>
  request<TeamMember>(`${TEAM_PATH}/${id}/roles`, { method: "PUT", body: JSON.stringify({ roles }) });

/** Forgets the PIN and any lockout, and signs them out; they choose a new PIN within 24 hours. */
export const clearPin = (id: string) => request<TeamMember>(`${TEAM_PATH}/${id}/clear-pin`, { method: "POST" });

/** Removes them from the team; their history stays, and they can be reactivated. */
export const deactivate = (id: string) => request<TeamMember>(`${TEAM_PATH}/${id}/deactivate`, { method: "POST" });

export const reactivate = (id: string) => request<TeamMember>(`${TEAM_PATH}/${id}/reactivate`, { method: "POST" });

// ---- Back office: Khaidai Admin signs in with email, password and an authenticator code ----

/** The Khaidai Admin signed in on this device. */
export type AdminMe = { email: string };

/** What a setup link shows a new Khaidai Admin: whose account it is, and the authenticator QR code's contents. */
export type AdminSetup = { email: string; totpUri: string };

export type NewRestaurant = {
  nameEn: string;
  nameBn: string;
  slug: string;
  owner: { name: string; phone: string };
};

export const adminSignIn = (email: string, password: string, code: string) =>
  post("/api/admin/sign-in", { email, password, code });

export const adminSignOut = () => post("/api/admin/sign-out");

/** Who is signed in to the back office on this device, or null when nobody is. */
export const getAdminMe = () => orNullWhen(401, () => request<AdminMe>("/api/admin/me"));

/** Adds a Khaidai Admin; the setup link carries the returned token and is for the new Khaidai Admin only. */
export const addAdmin = (email: string) =>
  request<{ setupToken: string }>("/api/admin/admins", { method: "POST", body: JSON.stringify({ email }) });

/** The setup link's account, or null when the link has been used or has run out. */
export const getAdminSetup = (setupToken: string) =>
  orNullWhen(404, () => request<AdminSetup>(adminSetupPath(setupToken)));

/** Chooses the new Khaidai Admin's password and proves the authenticator is set up; this also signs in. */
export const finishAdminSetup = (setupToken: string, password: string, code: string) =>
  post(adminSetupPath(setupToken), { password, code });

/** Creates a Restaurant with its first Owner, who then has 24 hours to choose a PIN. */
export const createRestaurant = (restaurant: NewRestaurant) =>
  request<{ slug: string }>("/api/admin/restaurants", { method: "POST", body: JSON.stringify(restaurant) });

const adminSetupPath = (setupToken: string) => `/api/admin/setup/${encodeURIComponent(setupToken)}`;

async function orNullWhen<T>(status: number, call: () => Promise<T>): Promise<T | null> {
  try {
    return await call();
  } catch (e) {
    if (e instanceof ApiError && e.status === status) {
      return null;
    }
    throw e;
  }
}

export function formatTaka(poisha: number): string {
  const taka = (poisha / 100).toLocaleString("en-IN", {
    minimumFractionDigits: poisha % 100 ? 2 : 0,
    maximumFractionDigits: 2,
  });

  return `৳${taka}`;
}
