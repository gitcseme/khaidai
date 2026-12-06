// The one TypeScript client both apps use to talk to the Khaidai API.
// Money is always in poisha (1 taka = 100 poisha).

export type Language = "en" | "bn";

/** A Menu text in English and Bangla; either may be missing. */
export type Bilingual = { en: string | null; bn: string | null };

/** The text in `language`, or in the other language when it is missing there; "" when it has neither. */
export function inLanguage(text: Bilingual, language: Language): string {
  const other: Language = language === "en" ? "bn" : "en";

  return text[language] ?? text[other] ?? "";
}

/** "Serves 2" or "Serves 2–3", or null when the Restaurant didn't say. */
export function servesLabel(item: { servesMin: number | null; servesMax: number | null }, language: Language) {
  if (item.servesMin === null) {
    return null;
  }

  const count = item.servesMax !== null && item.servesMax !== item.servesMin
    ? `${item.servesMin}–${item.servesMax}`
    : `${item.servesMin}`;

  return language === "bn" ? `${toBanglaDigits(count)} জনের জন্য` : `Serves ${count}`;
}

const toBanglaDigits = (text: string) => text.replace(/[0-9]/g, (d) => "০১২৩৪৫৬৭৮৯"[Number(d)]);

export type MenuItem = {
  id: string;
  name: Bilingual;
  shortDescription: Bilingual;
  longDescription: Bilingual;
  ingredients: Bilingual;
  pricePoisha: number;
  servesMin: number | null;
  servesMax: number | null;
};

export type MenuCategory = {
  id: string;
  name: Bilingual;
  items: MenuItem[];
};

/** The Menu as Guests at a Table see it: Hidden Menu Items never reach it. */
export type TableMenu = {
  restaurant: Bilingual;
  table: string;
  defaultLanguage: Language;
  categories: MenuCategory[];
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

/** What a Staff member's Roles may allow; the API alone decides which Roles allow which. */
export type StaffPermission =
  | "Kitchen"
  | "VoidItems"
  | "TableCodesAndMessages"
  | "WaiterCalls"
  | "SubmitRoundsForGuests"
  | "PaymentsAndPhones"
  | "RunTheRestaurant"
  | "ManageStaff"
  | "ManageManagersAndOwners"
  | "OrdersList";

/** The Staff member signed in on this device, and what their Roles allow. */
export type StaffMe = {
  name: string;
  restaurantSlug: string;
  roles: StaffRole[];
  permissions: StaffPermission[];
  /** The Roles they may give on the Team screen, and whose holders they may manage. */
  manageableRoles: StaffRole[];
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
  /** Whether the Staff member looking at the Team may manage them. */
  canManage: boolean;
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

// ---- The Menu editor: a Manager's in the Staff app, and the same for Khaidai Admin in the back office ----

export type EditorItem = {
  id: string;
  categoryId: string;
  name: Bilingual;
  shortDescription: Bilingual;
  longDescription: Bilingual;
  ingredients: Bilingual;
  /** Like all money, in poisha; Khaidai prices a Menu Item in whole taka. */
  pricePoisha: number;
  servesMin: number | null;
  servesMax: number | null;
  hidden: boolean;
};

export type EditorCategory = { id: string; name: Bilingual; items: EditorItem[] };

/** The whole Menu, Hidden Menu Items included. */
export type EditorMenu = { defaultLanguage: Language; categories: EditorCategory[] };

/** A Menu Item to add or change: serves-N is one number (servesMax null) or a range. */
export type MenuItemDraft = Omit<EditorItem, "id">;

export type MenuEdit = { at: string; editor: "Staff" | "KhaidaiAdmin"; by: string; what: string };

/** One Restaurant's Menu editor; every change is recorded against whoever is signed in. */
export type MenuEditorApi = ReturnType<typeof menuEditorApi>;

const put = (path: string, body: unknown) => request<void>(path, { method: "PUT", body: JSON.stringify(body) });

function menuEditorApi(base: string) {
  return {
    getMenu: () => request<EditorMenu>(base),
    getEdits: () => request<MenuEdit[]>(`${base}/edits`),
    addCategory: (name: Bilingual) =>
      request<EditorCategory>(`${base}/categories`, { method: "POST", body: JSON.stringify({ name }) }),
    renameCategory: (id: string, name: Bilingual) => put(`${base}/categories/${id}`, { name }),
    /** Every Category, once each, in the new order. */
    orderCategories: (ids: string[]) => put(`${base}/category-order`, { ids }),
    addItem: (item: MenuItemDraft) =>
      request<EditorItem>(`${base}/items`, { method: "POST", body: JSON.stringify(item) }),
    updateItem: (id: string, item: MenuItemDraft) => put(`${base}/items/${id}`, item),
    /** Every Menu Item of the Category, once each, in the new order. */
    orderItems: (categoryId: string, ids: string[]) => put(`${base}/categories/${categoryId}/item-order`, { ids }),
    setDefaultLanguage: (language: Language) => put(`${base}/default-language`, { language }),
  };
}

/** The signed-in Manager's or Owner's own Restaurant. */
export const staffMenuEditor = menuEditorApi("/api/staff/menu");

/** Khaidai Admin editing a Restaurant's Menu on its behalf. */
export const adminMenuEditor = (slug: string) =>
  menuEditorApi(`/api/admin/restaurants/${encodeURIComponent(slug)}/menu`);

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

export type AdminRestaurant = { slug: string; name: Bilingual };

/** Every Restaurant, for Khaidai Admin to open its Menu. */
export const getAdminRestaurants = () => request<AdminRestaurant[]>("/api/admin/restaurants");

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

/** Taka as typed by a person, in poisha as the API counts money. */
export const poishaFromTaka = (taka: number): number => Math.round(taka * 100);

/** Poisha as the API counts money, in taka for a person to read or type. */
export const takaFromPoisha = (poisha: number): number => poisha / 100;
