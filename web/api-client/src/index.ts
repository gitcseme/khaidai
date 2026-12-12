// The one TypeScript client both apps use to talk to the Khaidai API.
// Money is always in poisha (1 taka = 100 poisha). Every call answers with an Outcome (see request.ts).

import { request, type CallOptions, type Outcome, type RequestOptions } from "./request";

export * from "./request";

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

/** One answer within an Option Group, such as Full or Extra egg. */
export type MenuOption = {
  id: string;
  name: Bilingual;
  /** Added to the Menu Item's price when picked; whole taka, in poisha. */
  priceAdditionPoisha: number;
  /** With servesMax, the serves-N picking it gives instead of the Menu Item's; null leaves that. */
  servesMin: number | null;
  servesMax: number | null;
};

/** A question a Guest answers about a Menu Item: pick one or pick several (up to maxPicks), required or optional. */
export type OptionGroup = {
  id: string;
  name: Bilingual;
  pickSeveral: boolean;
  required: boolean;
  /** Pick-several only: at most this many; null for no maximum. */
  maxPicks: number | null;
  options: MenuOption[];
};

/** What a Menu Item is or contains, from Khaidai's fixed list. */
export type MenuTag = "Vegetarian" | "ContainsBeef" | "ContainsSeafood" | "ContainsNuts";

/** The fixed list, in the order Guests see it. */
export const MENU_TAGS: readonly MenuTag[] = ["Vegetarian", "ContainsBeef", "ContainsSeafood", "ContainsNuts"];

const TAG_LABELS: Record<MenuTag, Record<Language, string>> = {
  Vegetarian: { en: "Vegetarian", bn: "নিরামিষ" },
  ContainsBeef: { en: "Contains beef", bn: "গরুর মাংস আছে" },
  ContainsSeafood: { en: "Contains seafood", bn: "সামুদ্রিক খাবার আছে" },
  ContainsNuts: { en: "Contains nuts", bn: "বাদাম আছে" },
};

export const tagLabel = (tag: MenuTag, language: Language) => TAG_LABELS[tag][language];

/** The highest spice level; 0 is not spicy. */
export const MAX_SPICE_LEVEL = 3;

/** "Not spicy", or "Spicy 🌶🌶" for level 2; null when the Restaurant didn't say. */
export function spiceLabel(level: number | null, language: Language): string | null {
  if (level === null) {
    return null;
  }

  if (level === 0) {
    return language === "bn" ? "ঝাল নেই" : "Not spicy";
  }

  return `${language === "bn" ? "ঝাল" : "Spicy"} ${"🌶".repeat(level)}`;
}

export type MenuItem = {
  id: string;
  name: Bilingual;
  shortDescription: Bilingual;
  longDescription: Bilingual;
  ingredients: Bilingual;
  pricePoisha: number;
  servesMin: number | null;
  servesMax: number | null;
  optionGroups: OptionGroup[];
  tags: MenuTag[];
  /** From 0, not spicy, to 3; null when unsaid. */
  spiceLevel: number | null;
  /** A Manager's pick, highlighted to Guests. */
  recommended: boolean;
  /** Among the Restaurant's most ordered over the past week, counted by paid Orders; a Sold Out one keeps it. */
  popular: boolean;
  /** Sold Out for the rest of the business day: shown greyed, and it can't be added. */
  soldOut: boolean;
  /** Outside its Category's Serving Hours: when they start again, "HH:mm" in Bangladesh time; null when it can be ordered. */
  availableFrom: string | null;
  /** In order: the first is its thumbnail on the Menu. None: the Menu shows its initials instead. */
  photos: MenuPhoto[];
  /** Its short video once it is ready, first in the detail page's gallery; null when it has none. */
  video: MenuVideo | null;
};

/** A Menu Item's photo, 4:3: a small thumbnail for the Menu row, and a large one for the detail page's gallery. */
export type MenuPhoto = { thumbnailUrl: string; largeUrl: string };

/**
 * A Menu Item's video: its poster, how long it lasts, and two sizes of H.264 MP4, so a phone on mobile data can pick
 * the smaller and say how much it will download before the Guest taps.
 */
export type MenuVideo = { posterUrl: string; seconds: number; small: MenuVideoFile; large: MenuVideoFile };

/** One size of a video: 360p (small) or 480p (large). */
export type MenuVideoFile = { url: string; bytes: number; width: number; height: number };

/** The longest video a Menu Item may have; the Menu editor trims longer ones before they are sent. */
export const MOST_VIDEO_SECONDS = 15;

/** Whether a Guest at the Table can add it now: neither Sold Out nor outside its Serving Hours. */
export const canOrder = (item: MenuItem) => !item.soldOut && item.availableFrom === null;

/** The most Options a Guest may pick in a group. */
export const mostPicks = (group: OptionGroup) => (group.pickSeveral ? (group.maxPicks ?? group.options.length) : 1);

/**
 * A Menu Item with these Options picked: the Options in Menu order, the price of one, how many it serves (the first
 * picked Option that says, else the Menu Item), and whether every required Option Group is answered.
 */
export function picked(item: MenuItem, optionIds: readonly string[]) {
  const options = item.optionGroups.flatMap((g) => g.options).filter((o) => optionIds.includes(o.id));
  const serves = options.find((o) => o.servesMin !== null) ?? item;

  return {
    options,
    unitPricePoisha: item.pricePoisha + options.reduce((sum, o) => sum + o.priceAdditionPoisha, 0),
    serves: { servesMin: serves.servesMin, servesMax: serves.servesMax },
    complete: item.optionGroups.every((g) => !g.required || g.options.some((o) => optionIds.includes(o.id))),
  };
}

/** The longest note a Guest may add to a line for the Kitchen, such as "less oil". */
export const MAX_NOTE_LENGTH = 100;

/** The time window a Category's Menu Items can be ordered in, "HH:mm" in Bangladesh time; until may be past midnight. */
export type ServingHours = { from: string; until: string };

export type MenuCategory = {
  id: string;
  name: Bilingual;
  /** null: all day. */
  servingHours: ServingHours | null;
  items: MenuItem[];
  /** One of CATEGORY_COLOURS: a Menu Item of it with no photo shows its initials on it. */
  colour: string;
};

/** The colours a Category can have, "#rrggbb", each dark enough for white initials; new ones get them in turn. */
export const CATEGORY_COLOURS = ["#d9480f", "#2b8a3e", "#1971c2", "#9c36b5", "#c92a2a", "#0c8599", "#5f3dc4", "#e67700"];

/** The Menu as Guests at a Table see it: Hidden Menu Items never reach it. */
export type TableMenu = {
  restaurant: Bilingual;
  table: string;
  defaultLanguage: Language;
  categories: MenuCategory[];
};

/** A Cart line as sent: a Menu Item, the Options picked for it, a quantity and an optional note. */
export type LineRequest = {
  menuItemId: string;
  quantity: number;
  optionIds: string[];
  note: string | null;
};

export type RoundSent = {
  roundId: string;
  orderId: string;
};

/** A sent line, as it was when the Round arrived. */
export type KitchenLine = {
  id: string;
  name: string;
  quantity: number;
  unitPricePoisha: number;
  /** The picked Options' names, in Menu order. */
  options: string[];
  note: string | null;
  /** When Staff Voided the item, why; null while it stands. */
  voidReason: VoidReason | null;
};

/** What a Kitchen screen may undo of a Round now: its last step, for `secondsLeft` more (null: a Manager, any time). */
export type KitchenUndo = { step: "Accepted" | "EtaChanged" | "Ready"; secondsLeft: number | null };

/** Why a whole Round, or an item, is Voided: the fixed list. */
export type VoidReason = "SoldOut" | "GuestChangedMind" | "WrongItem" | "MistakenOrPrank" | "Other";

export const VOID_REASONS: { reason: VoidReason; label: string }[] = [
  { reason: "SoldOut", label: "Sold out" },
  { reason: "GuestChangedMind", label: "Guest changed mind" },
  { reason: "WrongItem", label: "Wrong item" },
  { reason: "MistakenOrPrank", label: "Mistaken or prank Round" },
  { reason: "Other", label: "Other" },
];

/** The ETAs the Kitchen may give, in minutes. */
export const ETA_PRESETS = [10, 15, 20, 30, 45] as const;

export type KitchenRound = {
  id: string;
  orderId: string;
  table: string;
  /** The display name of the Guest who sent it, or of the Staff member who sent it for the Guests. */
  by: string;
  byStaff: boolean;
  sentAt: string;
  status: RoundStatus;
  /** While Cooking, the ETA last given. */
  etaMinutes: number | null;
  /** While Cooking, how long until the ETA runs out when this was read; below 0 when late. */
  readyInSeconds: number | null;
  /** What this screen may undo now; null when nothing. */
  undo: KitchenUndo | null;
  voidReason: VoidReason | null;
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
  | "OrdersList"
  /** Undo a Round's Accept, ETA change or Ready after the Kitchen's 10 seconds. */
  | "ChangeRoundsLater";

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

const tableMenuPath = (tableKey: string) => `/api/tables/${encodeURIComponent(tableKey)}/menu`;

/** The Menu at a Table. The Guest app renders it on its server, which passes the API's own `baseUrl`. */
export const getTableMenu = (tableKey: string, options?: RequestOptions) =>
  request<TableMenu>(tableMenuPath(tableKey), {}, options);

/** `roundId` comes from the phone, so resending after a dropped connection never duplicates the Round. */
export const sendRound = (tableKey: string, roundId: string, lines: LineRequest[]) =>
  request<RoundSent>(`/api/tables/${encodeURIComponent(tableKey)}/rounds`, {
    method: "POST",
    body: JSON.stringify({ id: roundId, lines }),
  });

// ---- Joining a Table: a phone enters the Table Code Staff tell the Guests seated there ----

const tablePath = (tableKey: string) => `/api/tables/${encodeURIComponent(tableKey)}`;

/**
 * Whether this phone has joined the Table for its current visit, so it stays joined after a refresh, and the
 * display name it joined with (null when it hasn't). When it hasn't: `removed` if Staff removed it from the visit's
 * Order, which it can't rejoin; `movedTo`, the key of the Table Staff moved its Order to, which it follows.
 */
export type Joined = { joined: boolean; name: string | null; removed: boolean; movedTo: string | null };

/** The Table Code is 4 digits. */
export const TABLE_CODE_LENGTH = 4;

/** The longest display name a Guest may pick. */
export const MAX_NAME_LENGTH = 30;

/** The highest quantity a Guest sends on one line of a Round. */
export const MAX_QUANTITY_PER_LINE = 20;

/** The most lines a Guest sends in one Round. */
export const MAX_LINES_PER_ROUND = 30;

/** The shortest wait, in seconds, between two Rounds from one phone. */
export const ROUND_WAIT_SECONDS = 5;

/** The most phones joined to one Order at a time. */
export const MAX_PHONES_PER_ORDER = 15;

export const getJoined = (tableKey: string) => request<Joined>(`${tablePath(tableKey)}/joined`);

/**
 * Joins this phone to the Table under the display name its Guest picked. A wrong code is rejected (401) with the
 * tries left; after 5 wrong ones the phone waits 5 minutes (423). A deleted Table is rejected with 410.
 */
export const joinTable = (tableKey: string, code: string, name: string) =>
  request<Joined>(
    `${tablePath(tableKey)}/join`,
    { method: "POST", body: JSON.stringify({ code, name }) },
    { rejects: [401] },
  );

// ---- The shared Order: every phone at a Table sees the others' Carts live, and every Round ----

/** Another Guest's Cart, as their phone last published it. `guestId` stays one phone's through the visit. */
export type GuestCart = { guestId: string; guest: string; lines: LineRequest[] };

/** Where a Round is, as Guests and the Kitchen see it. "Voided": removed whole by Staff before it was Accepted. */
export type RoundStatus = "WaitingForKitchen" | "Cooking" | "Ready" | "Voided";

/** A sent line, frozen as it was when the Round arrived. */
export type OrderLine = {
  id: string;
  menuItemId: string;
  name: Bilingual;
  quantity: number;
  options: Bilingual[];
  note: string | null;
  /** Staff Voided it: it stays on the list crossed out, "removed by Staff", and counts toward nothing. */
  voided: boolean;
};

/**
 * A sent Round: `by` is its Guest's display name, or empty when Staff sent it (`byStaff`, shown "by Staff"); `mine`
 * when this phone sent it.
 */
export type OrderRound = {
  id: string;
  by: string;
  byStaff: boolean;
  mine: boolean;
  sentAt: string;
  status: RoundStatus;
  /** While Cooking, the ETA the Kitchen gave. */
  etaMinutes: number | null;
  /** While Cooking, how long until the ETA runs out when this was read; below 0 when late. */
  readyInSeconds: number | null;
  lines: OrderLine[];
};

/** The Order as this phone sees it: its own name, the others' Carts (its own stays on the phone) and every Round. */
export type TableOrder = { me: string; carts: GuestCart[]; rounds: OrderRound[] };

/** Only a phone that entered the Table Code sees it (forbidden otherwise). */
export const getTableOrder = (tableKey: string) => request<TableOrder>(`${tablePath(tableKey)}/order`);

/** Publishes this phone's whole Cart for the rest of the Table; it replaces what the phone published before. */
export const publishCart = (tableKey: string, lines: LineRequest[]) =>
  request<void>(`${tablePath(tableKey)}/cart`, { method: "PUT", body: JSON.stringify({ lines }) });

/** Why a sent line wasn't copied: Voided, Sold Out, or NotOrderable (Hidden, outside Serving Hours, Options changed). */
export type SkipReason = "Voided" | "SoldOut" | "NotOrderable";

/** Picks copied from a sent Round, for this phone's Cart, and the lines left out by their sent names. */
export type CopiedPicks = { lines: LineRequest[]; skipped: { name: Bilingual; reason: SkipReason }[] };

/**
 * "Copy <Guest>'s picks to my Cart": every line of a Round the kitchen has received, with its quantity, Options and
 * note, by the Menu as it is now. Only while the Order is open (notFound after).
 */
export const copyRound = (tableKey: string, roundId: string) =>
  request<CopiedPicks>(`${tablePath(tableKey)}/rounds/${encodeURIComponent(roundId)}/picks`);

/** "+ Me too" on one line of a sent Round: once, with its Options, not its Guest's note. */
export const meTooFromRound = (tableKey: string, roundId: string, lineId: string) =>
  request<CopiedPicks>(
    `${tablePath(tableKey)}/rounds/${encodeURIComponent(roundId)}/lines/${encodeURIComponent(lineId)}/picks`,
  );

/** The Kitchen queue of the signed-in Staff member's own Restaurant. */
export const getKitchenRounds = () => request<KitchenRound[]>("/api/kitchen/rounds");

const kitchenStep = (roundId: string, step: string, body?: unknown) =>
  request<void>(`/api/kitchen/rounds/${encodeURIComponent(roundId)}/${step}`, {
    method: "POST",
    body: body === undefined ? undefined : JSON.stringify(body),
  });

/** Accepts a whole Round with an ETA from the presets. */
export const acceptRound = (roundId: string, etaMinutes: number) => kitchenStep(roundId, "accept", { etaMinutes });

/** A new ETA for a cooking Round, counted from now. */
export const changeEta = (roundId: string, etaMinutes: number) => kitchenStep(roundId, "eta", { etaMinutes });

export const markReady = (roundId: string) => kitchenStep(roundId, "ready");

/** Takes back the Round's last step: for about 10 seconds on the Kitchen screen, later only as a Manager. */
export const undoRound = (roundId: string) => kitchenStep(roundId, "undo");

/** Voids a whole Round before it is Accepted. A sensitive action: step up with the PIN first (403 without it). */
export const voidRound = (roundId: string, reason: VoidReason) => kitchenStep(roundId, "void", { reason });

/**
 * Voids one item, at any status until the Bill is paid (Kitchen, Cashier, Manager, Owner). A sensitive action:
 * step up with the PIN first (403 without it).
 */
export const voidItem = (roundId: string, lineId: string, reason: VoidReason) =>
  request<void>(`/api/staff/rounds/${encodeURIComponent(roundId)}/lines/${encodeURIComponent(lineId)}/void`, {
    method: "POST",
    body: JSON.stringify({ reason }),
  });

// ---- A Table's Order on the Staff app: Rounds sent for Guests without a phone, and Voids ----

/** A Round as Staff see it at a Table: `by` is the Guest, or the Staff member who sent it for them. */
export type StaffRound = {
  id: string;
  by: string;
  byStaff: boolean;
  sentAt: string;
  status: RoundStatus;
  lines: KitchenLine[];
};

/**
 * A Table and every Round of its open Order, oldest first; none when no Order is open. `key` opens the Table's Menu
 * (getTableMenu), which Staff order from.
 */
export type StaffTableOrder = {
  tableId: string;
  table: string;
  key: string;
  rounds: StaffRound[];
  /** The open Order's id; null when the Table has none. */
  orderId: string | null;
  /** The Table's most recent paid Bill, which a Manager may reopen; null before one. */
  lastPaidBill: TableBillRef | null;
  /** The Table's reopened Bills, waiting to be settled again. */
  reopenedBills: TableBillRef[];
};

/** A Bill a Table's visit paid, by its number. */
export type TableBillRef = { orderId: string; number: number };

export const getStaffTableOrder = (tableId: string) =>
  request<StaffTableOrder>(`/api/staff/tables/${encodeURIComponent(tableId)}/order`);

/** A Round for the Table's Guests (Waiter, Cashier, Manager, Owner); `roundId` makes a retry never duplicate it. */
export const sendRoundForGuests = (tableId: string, roundId: string, lines: LineRequest[]) =>
  request<RoundSent>(`/api/staff/tables/${encodeURIComponent(tableId)}/rounds`, {
    method: "POST",
    body: JSON.stringify({ id: roundId, lines }),
  });

/** The Menu as Kitchen marks it Sold Out: every Menu Item Guests see, by Category. */
export type SoldOutCategory = { id: string; name: Bilingual; items: { id: string; name: Bilingual; soldOut: boolean }[] };

export const getKitchenMenu = () => request<SoldOutCategory[]>("/api/kitchen/menu");

/** Sold Out until the business-day cut-off, when it resets by itself; false puts it back on sale now. */
export const setSoldOut = (menuItemId: string, soldOut: boolean) =>
  request<void>(`/api/kitchen/menu/${menuItemId}/sold-out`, { method: "PUT", body: JSON.stringify({ soldOut }) });

// ---- Manager screens: what the server raises so nothing waits unnoticed, and when it raises it ----

/** A Round the Kitchen hasn't Accepted within the escalation time; it stays raised until someone Accepts it. */
export type LateRound = { id: string; orderId: string; table: string; by: string; sentAt: string };

/** An open Order with no new Round for longer than the idle limit; flagged, never closed by itself. */
export type IdleOrder = { id: string; table: string; lastRoundAt: string };

/** A Waiter Call nobody answered within the escalation time; it stays raised until someone taps "Going". */
export type LateWaiterCall = { id: string; table: string; by: string; calledAt: string };

export type ManagerAlerts = { lateRounds: LateRound[]; idleOrders: IdleOrder[]; lateWaiterCalls: LateWaiterCall[] };

/** The live hint Manager screens hear when something they raise changes. */
export const ALERTS_HINT = "manager.alerts";

export const getAlerts = () => request<ManagerAlerts>("/api/staff/alerts");

/** When the server raises things: escalation time 1–30 minutes, idle limit 1–24 hours. */
export type RestaurantSettings = { escalationMinutes: number; idleLimitHours: number };

export const getSettings = () => request<RestaurantSettings>("/api/staff/settings");

export const changeSettings = (settings: RestaurantSettings) =>
  request<RestaurantSettings>("/api/staff/settings", { method: "PUT", body: JSON.stringify(settings) });

// ---- The Bill: how a Manager has it worked out, the Bill every phone sees, and "Ask for the Bill" ----

/** The VAT rates a Restaurant may charge, in percent; 0 is none. */
export const VAT_RATES = [0, 5, 15] as const;

/** The highest service charge, in percent of the subtotal. */
export const MAX_SERVICE_CHARGE_PERCENT = 20;

/**
 * How a Restaurant's Bills are worked out; with `pricesIncludeVat`, VAT is extracted from Menu prices, not added.
 * `bin` is the Restaurant's VAT Business Identification Number (9 or 13 digits) on its paid Bills; null until set.
 */
export type BillSettings = {
  vatPercent: number;
  pricesIncludeVat: boolean;
  serviceChargePercent: number;
  bin: string | null;
};

export const getBillSettings = () => request<BillSettings>("/api/staff/settings/bill");

export const changeBillSettings = (settings: BillSettings) =>
  request<BillSettings>("/api/staff/settings/bill", { method: "PUT", body: JSON.stringify(settings) });

/** An item on the Bill: a sent line not Voided, at the price frozen when its Round arrived. */
export type BillLine = {
  name: Bilingual;
  options: Bilingual[];
  quantity: number;
  unitPricePoisha: number;
  totalPoisha: number;
};

/**
 * The Bill of the Table's open Order, in poisha: subtotal, service charge, VAT (added, or included in the prices),
 * and `roundingPoisha` (0 or below) taking the total down to whole taka. `billRequested` once a phone asked for it.
 */
export type Bill = {
  lines: BillLine[];
  subtotalPoisha: number;
  serviceChargePercent: number;
  serviceChargePoisha: number;
  vatPercent: number;
  pricesIncludeVat: boolean;
  vatPoisha: number;
  roundingPoisha: number;
  totalPoisha: number;
  billRequested: boolean;
  /** What the Discount takes off the subtotal; 0 without one. Its reason is for Staff only (StaffBill). */
  discountPoisha: number;
};

/** Only a phone that entered the Table Code sees it (forbidden otherwise). */
export const getBill = (tableKey: string) => request<Bill>(`${tablePath(tableKey)}/bill`);

/** "Ask for the Bill": lights the Table up for Staff; rejected (409) before the first Round. */
export const askForTheBill = (tableKey: string) =>
  request<void>(`${tablePath(tableKey)}/bill-request`, { method: "POST" });

/** A Table whose Guests asked for the Bill, lit up for Waiters, Cashiers and Managers. */
export type BillRequest = { tableId: string; table: string; billRequestedAt: string };

export const getBillRequests = () => request<BillRequest[]>("/api/staff/bill-requests");

// ---- Waiter Calls: one tap on a phone at the Table, answered with "Going" on Waiter, Cashier and Manager screens ----

/**
 * The Table's Waiter Call as every phone there sees it: none; `Called` by a Guest (`by`), whom `mine` says is this
 * phone; or `Coming` once Staff tapped "Going", until `callAgainAt`. No Staff name reaches the phones.
 */
export type WaiterCall =
  | { status: "None"; by: null; mine: false; callAgainAt: null }
  | { status: "Called"; by: string; mine: boolean; callAgainAt: null }
  | { status: "Coming"; by: null; mine: false; callAgainAt: string };

/** Only a phone that entered the Table Code sees it (forbidden otherwise). */
export const getWaiterCall = (tableKey: string) => request<WaiterCall>(`${tablePath(tableKey)}/waiter-call`);

/** "Call Waiter": a tap while a call is open changes nothing; rejected (409) within a minute of Staff answering. */
export const callWaiter = (tableKey: string) => request<void>(`${tablePath(tableKey)}/waiter-call`, { method: "POST" });

/** Only the phone that called cancels (forbidden otherwise). */
export const cancelWaiterCall = (tableKey: string) =>
  request<void>(`${tablePath(tableKey)}/waiter-call`, { method: "DELETE" });

/**
 * A Table's Waiter Call on the Staff screens that answer them: it rings until someone taps "Going" (`goingBy`), and
 * stays a minute after, so the team sees who took it.
 */
export type StaffWaiterCall = {
  id: string;
  tableId: string;
  table: string;
  by: string;
  calledAt: string;
  goingBy: string | null;
  goingAt: string | null;
};

export const getWaiterCalls = () => request<StaffWaiterCall[]>("/api/staff/waiter-calls");

/** "Going": answers the call, recorded against the signed-in Staff member. */
export const goToWaiterCall = (callId: string) =>
  request<void>(`/api/staff/waiter-calls/${callId}/going`, { method: "POST" });

// ---- Table Messages: any Staff member sends one from a Table's card; every phone at the Table reads it ----

/** The fixed Table Messages, sent with one tap. */
export type TableMessagePreset = "FoodLate" | "ComeToCounter" | "KitchenClosingSoon" | "ItemNoLongerAvailable";

/** Each preset's words in English and Bangla, in the order Staff see them; each phone reads its Guest's language. */
export const TABLE_MESSAGE_PRESETS: Record<TableMessagePreset, { en: string; bn: string }> = {
  FoodLate: { en: "Your food will be a little late", bn: "আপনার খাবার আসতে একটু দেরি হবে" },
  ComeToCounter: { en: "Please come to the counter", bn: "অনুগ্রহ করে কাউন্টারে আসুন" },
  KitchenClosingSoon: { en: "The kitchen closes in 15 minutes", bn: "১৫ মিনিট পর রান্নাঘর বন্ধ হয়ে যাবে" },
  ItemNoLongerAvailable: {
    en: "We're sorry, an item you ordered is no longer available",
    bn: "দুঃখিত, আপনার অর্ডার করা একটি আইটেম আর পাওয়া যাচ্ছে না",
  },
};

/** The longest text Staff may write in a Table Message. */
export const MAX_TABLE_MESSAGE_LENGTH = 160;

/** A Table Message as every phone at the Table reads it: a preset or Staff's own text, signed by the Restaurant. */
export type TableMessage =
  | { id: string; preset: TableMessagePreset; text: null; sentAt: string }
  | { id: string; preset: null; text: string; sentAt: string };

/** What a Table Message says in `language`: a preset in the Guest's language, or Staff's own text as written. */
export const tableMessageText = (message: TableMessage, language: Language) =>
  message.preset ? TABLE_MESSAGE_PRESETS[message.preset][language] : message.text;

/** The visit's messages, oldest first. Only a phone that entered the Table Code reads them (forbidden otherwise). */
export const getTableMessages = (tableKey: string) => request<TableMessage[]>(`${tablePath(tableKey)}/messages`);

/** Sends a preset or free text; rejected (429) over the Table's limit, saying how long to wait. */
export const sendTableMessage = (tableId: string, message: { preset: TableMessagePreset } | { text: string }) =>
  request<void>(`/api/staff/tables/${tableId}/messages`, { method: "POST", body: JSON.stringify(message) });

// ---- Settling the Bill: Payments at the counter, the Bill number, and the paid Bill the phones keep ----

export type PaymentMethod = "Cash" | "Card";

/** One amount taken at the counter toward a Bill; `by` is the Staff member who took it. */
export type Payment = { method: PaymentMethod; amountPoisha: number; paidAt: string; by: string };

/** The open Order's Bill at the counter: what it comes to, what was paid toward it, and what is still owed. */
export type StaffBill = {
  bill: Bill;
  payments: Payment[];
  paidPoisha: number;
  owedPoisha: number;
  /** The Bill is over Tk 25,000: the buyer's name and BIN are required to settle it. */
  buyerRequired: boolean;
  /** Why the Manager gave the Bill's Discount; null without one. */
  discountReason: string | null;
};

/** Cashiers, Managers and Owners only. An empty Bill while the Table has no open Order. */
export const getStaffBill = (tableId: string) =>
  request<StaffBill>(`/api/staff/tables/${encodeURIComponent(tableId)}/bill`);

/** A Payment as the Cashier enters it; the challan number and the buyer go on the Bill. */
export type PaymentRequest = {
  method: PaymentMethod;
  amountPoisha: number;
  vatChallanNumber: string | null;
  buyerName: string | null;
  buyerBin: string | null;
};

/** `paid` when it settled the Bill: the Bill has its number, and the Table its new Table Code. */
export type PaymentResult = { paid: boolean; owedPoisha: number; billNumber: number | null; newTableCode: string | null };

/**
 * Records a Payment; rejected (422) when it is more than what is still owed, or settles a Bill over Tk 25,000 without
 * the buyer, and (409) when the Table has no open Order.
 */
export const recordPayment = (tableId: string, payment: PaymentRequest) =>
  request<PaymentResult>(`/api/staff/tables/${encodeURIComponent(tableId)}/payments`, {
    method: "POST",
    body: JSON.stringify(payment),
  });

/** A line of a paid Bill, with its VAT the way the official VAT form lists it per line. */
export type PaidBillLine = {
  name: Bilingual;
  options: Bilingual[];
  quantity: number;
  unitPricePoisha: number;
  unitPriceBeforeVatPoisha: number;
  vatPercent: number;
  vatPoisha: number;
  totalWithVatPoisha: number;
};

/** A paid Bill: its number, the Restaurant that issued it, the buyer, and the Payments that settled it. */
export type PaidBill = {
  number: number;
  paidAt: string;
  restaurant: Bilingual;
  restaurantBin: string | null;
  vatChallanNumber: string | null;
  buyerName: string | null;
  buyerBin: string | null;
  lines: PaidBillLine[];
  subtotalPoisha: number;
  serviceChargePercent: number;
  serviceChargePoisha: number;
  vatPercent: number;
  pricesIncludeVat: boolean;
  vatPoisha: number;
  roundingPoisha: number;
  totalPoisha: number;
  /** The Payments that settled it; the phones never see which Staff member took them. */
  payments: Omit<Payment, "by">[];
  /** What the Discount took off the subtotal; 0 without one. */
  discountPoisha: number;
};

/** The paid Bill of the visit this phone was at; not found while its Order is open or if it never joined. */
export const getPaidBill = (tableKey: string) => request<PaidBill>(`${tablePath(tableKey)}/paid-bill`);

// ---- Manager and Cashier actions: Discounts, reopened Bills, Clear Table, moved Orders, removed phones, new Table Codes ----

const orderPath = (orderId: string) => `/api/staff/orders/${encodeURIComponent(orderId)}`;

const staffTablePath = (tableId: string) => `/api/staff/tables/${encodeURIComponent(tableId)}`;

/** The Bill of an Order by its id: the open one at a Table, or a reopened one no Table holds (Cashiers and up). */
export const getOrderBill = (orderId: string) => request<StaffBill>(`${orderPath(orderId)}/bill`);

// ---- The Orders list: what was sold on each calendar day (Bangladesh time), for Owners any day and Managers today ----

/**
 * Where an Order stands on the list: its Bill `Paid`; `InProgress` at its Table (today only); `Cleared`, not paid;
 * or `Reopened` and not settled again.
 */
export type OrderRowStatus = "Paid" | "InProgress" | "Cleared" | "Reopened";

/** One Order on the list; `completedAt` is when its Bill was paid or its Table Cleared, null while in progress. */
export type OrderRow = {
  orderId: string;
  status: OrderRowStatus;
  completedAt: string | null;
  table: string;
  billNumber: number | null;
  /** The Bill's total; the running total while in progress. */
  totalPoisha: number;
  /** Each method its Payments used, once, in the order first taken. */
  paymentMethods: PaymentMethod[];
};

/**
 * The Orders of the days `from` to `to` ("YYYY-MM-DD", both included): `count` paid Orders, whose totals sum to
 * `totalPoisha`. Orders in progress, Cleared or reopened are listed but count toward neither.
 */
export type OrdersList = { from: string; to: string; count: number; totalPoisha: number; orders: OrderRow[] };

/**
 * Today's Orders, or those of a range of days for an Owner; forbidden for a Manager asking for any day but today,
 * and rejected (422) for a range that runs backwards or over 366 days.
 */
export const getOrdersList = (range?: { from: string; to: string }) =>
  request<OrdersList>(
    range ? `/api/staff/orders?from=${encodeURIComponent(range.from)}&to=${encodeURIComponent(range.to)}` : "/api/staff/orders",
  );

/** A Payment toward an Order's Bill; settling a reopened Bill again keeps its number. */
export const recordOrderPayment = (orderId: string, payment: PaymentRequest) =>
  request<PaymentResult>(`${orderPath(orderId)}/payments`, { method: "POST", body: JSON.stringify(payment) });

/** A Discount on the whole Bill: a percentage (1 to 99) or a fixed amount in poisha, never both. */
export type DiscountRequest = { percent: number | null; amountPoisha: number | null; reason: string };

/**
 * Applies a Discount, replacing any the Bill had (Managers and Owners). A sensitive action: step up with the PIN
 * first. Rejected (409) when it would leave nothing to pay: a free meal is a Cleared Table.
 */
export const applyDiscount = (orderId: string, discount: DiscountRequest) =>
  request<void>(`${orderPath(orderId)}/discount`, { method: "POST", body: JSON.stringify(discount) });

/** Reopens a paid Bill to correct it (Managers and Owners, PIN first): it keeps its number; its Payments are set aside. */
export const reopenBill = (orderId: string, reason: string) =>
  request<void>(`${orderPath(orderId)}/reopen`, { method: "POST", body: JSON.stringify({ reason }) });

/** Clear Table: closes the open Order unpaid, with no Bill number (Managers and Owners, PIN first). */
export const clearTable = (tableId: string, reason: string) =>
  request<void>(`${staffTablePath(tableId)}/clear`, { method: "POST", body: JSON.stringify({ reason }) });

/** Moves the open Order to a free Table; its phones follow (Cashiers and up). Rejected (409) if that Table isn't free. */
export const moveOrder = (tableId: string, toTableId: string) =>
  request<void>(`${staffTablePath(tableId)}/move`, { method: "POST", body: JSON.stringify({ toTableId }) });

/** A new Table Code mid-visit, when it leaked (Managers and Owners); the phones already joined stay. */
export const newTableCode = (tableId: string) =>
  request<StaffTable>(`${staffTablePath(tableId)}/new-code`, { method: "POST" });

/** A phone joined to a Table's visit, by the display name its Guest picked. */
export type JoinedPhone = { id: string; name: string; joinedAt: string };

export const getJoinedPhones = (tableId: string) => request<JoinedPhone[]>(`${staffTablePath(tableId)}/phones`);

/** Removes a stranger's phone from the Order (Cashiers and up, PIN first): it can't rejoin that Order. */
export const removePhone = (tableId: string, phoneId: string, reason: string) =>
  request<void>(`${staffTablePath(tableId)}/phones/${encodeURIComponent(phoneId)}/remove`, {
    method: "POST",
    body: JSON.stringify({ reason }),
  });

// ---- Staff sign-in: phone number + 4-digit PIN, a server-side session in an httpOnly cookie ----

const post = (path: string, body?: unknown, options?: CallOptions) =>
  request<void>(path, { method: "POST", body: body === undefined ? undefined : JSON.stringify(body) }, options);

/** A wrong phone number or PIN is a rejection (401), not "signed out". */
export const signIn = (phone: string, pin: string) => post("/api/staff/sign-in", { phone, pin }, { rejects: [401] });

/** A new or cleared account (within 24 hours) chooses its PIN, which also signs in; 403: it can't choose one. */
export const choosePin = (phone: string, pin: string) =>
  post("/api/staff/choose-pin", { phone, pin }, { rejects: [403] });

/** Entering the PIN again before a sensitive action; it counts for about 2 minutes on this device. 403: wrong PIN. */
export const stepUp = (pin: string) => post("/api/staff/step-up", { pin }, { rejects: [403] });

export const signOut = () => post("/api/staff/sign-out");

/** Who is signed in on this device; signedOut when nobody is. */
export const getStaffMe = () => request<StaffMe>("/api/staff/me");

// ---- The Tables screen: every Role reads the Table Codes; Managers set up Tables and print their QR cards ----

export type StaffTable = {
  id: string;
  label: string;
  key: string;
  /** The Table Code Staff tell the Guests seated at this Table. */
  code: string;
  /** What the Table's QR code encodes, printed under it too. */
  shortUrl: string;
};

const TABLES_PATH = "/api/staff/tables";

export const getTables = () => request<StaffTable[]>(TABLES_PATH);

export const addTable = (label: string) =>
  request<StaffTable>(TABLES_PATH, { method: "POST", body: JSON.stringify({ label }) });

/** Its QR code stops working; a Table whose Order is still open can't be deleted. */
export const deleteTable = (id: string) => request<void>(`${TABLES_PATH}/${id}`, { method: "DELETE" });

/** The print-ready PDF: one QR card per Table. */
export const QR_CARDS_PATH = `${TABLES_PATH}/qr-cards.pdf`;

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
  optionGroups: EditorOptionGroup[];
  tags: MenuTag[];
  spiceLevel: number | null;
  /** A Restaurant has at most 5 Recommended Menu Items. */
  recommended: boolean;
  /** Marked by Kitchen; changed on the Kitchen screen, not in the editor. */
  soldOut: boolean;
  /** In order: the first is its thumbnail on the Menu. Added, removed and ordered on their own, not saved with it. */
  photos: EditorPhoto[];
  /** Its one video, added and removed on its own, not saved with it; null when it has none. */
  video: EditorVideo | null;
};

/** A Menu Item's photo in the editor; `thumbnailUrl` is null while Khaidai is still making its sizes. */
export type EditorPhoto = { id: string; thumbnailUrl: string | null };

/**
 * A Menu Item's video in the editor. `playUrl` is null while Khaidai is still making its sizes; `posterUrl` is null
 * until the first poster is made, and stays the old one until a new moment's poster is.
 */
export type EditorVideo = {
  id: string;
  seconds: number;
  posterAtSeconds: number;
  posterUrl: string | null;
  /** Khaidai is still making the poster at `posterAtSeconds`. */
  posterPending: boolean;
  playUrl: string | null;
};

/** An Option Group as the editor sends it: an id keeps an existing one, null makes a new one. */
export type EditorOptionGroup = Omit<OptionGroup, "id" | "options"> & { id: string | null; options: EditorOption[] };

export type EditorOption = Omit<MenuOption, "id"> & { id: string | null };

export type EditorCategory = {
  id: string;
  name: Bilingual;
  servingHours: ServingHours | null;
  items: EditorItem[];
  colour: string;
};

/** A Category to add or change: its name, and its Serving Hours (null for all day). */
export type CategoryDraft = {
  name: Bilingual;
  servingHours: ServingHours | null;
  /** One of CATEGORY_COLOURS; null keeps it, or gives a new Category the next in turn. */
  colour: string | null;
};

/**
 * The whole Menu, Hidden Menu Items included, how many photos Khaidai Admin lets the Restaurant give each Menu Item,
 * and whether each may have a video.
 */
export type EditorMenu = {
  defaultLanguage: Language;
  categories: EditorCategory[];
  maxPhotosPerMenuItem: number;
  videoAllowed: boolean;
};

/** A Menu Item to add or change: serves-N is one number (servesMax null) or a range. */
export type MenuItemDraft = Omit<EditorItem, "id" | "soldOut" | "photos" | "video">;

export type MenuEdit = { at: string; editor: "Staff" | "KhaidaiAdmin"; by: string; what: string };

/** One Restaurant's Menu editor; every change is recorded against whoever is signed in. */
export type MenuEditorApi = ReturnType<typeof menuEditorApi>;

const put = (path: string, body: unknown) => request<void>(path, { method: "PUT", body: JSON.stringify(body) });

function menuEditorApi(base: string) {
  return {
    getMenu: () => request<EditorMenu>(base),
    getEdits: () => request<MenuEdit[]>(`${base}/edits`),
    addCategory: (category: CategoryDraft) =>
      request<EditorCategory>(`${base}/categories`, { method: "POST", body: JSON.stringify(category) }),
    /** Renames it and sets its Serving Hours. */
    updateCategory: (id: string, category: CategoryDraft) => put(`${base}/categories/${id}`, category),
    /** Every Category, once each, in the new order. */
    orderCategories: (ids: string[]) => put(`${base}/category-order`, { ids }),
    addItem: (item: MenuItemDraft) =>
      request<EditorItem>(`${base}/items`, { method: "POST", body: JSON.stringify(item) }),
    updateItem: (id: string, item: MenuItemDraft) => put(`${base}/items/${id}`, item),
    /** Every Menu Item of the Category, once each, in the new order. */
    orderItems: (categoryId: string, ids: string[]) => put(`${base}/categories/${categoryId}/item-order`, { ids }),
    setDefaultLanguage: (language: Language) => put(`${base}/default-language`, { language }),
    /** A photo the browser has cropped and compressed (see `photoForUpload`), added after the Menu Item's others. */
    addPhoto: (itemId: string, photo: Blob) =>
      request<EditorPhoto>(`${base}/items/${itemId}/photos`, { method: "POST", body: photo }),
    removePhoto: (itemId: string, photoId: string) =>
      request<void>(`${base}/items/${itemId}/photos/${photoId}`, { method: "DELETE" }),
    /** Every photo of the Menu Item, once each, in the new order; the first is its thumbnail. */
    orderPhotos: (itemId: string, ids: string[]) => put(`${base}/items/${itemId}/photo-order`, { ids }),
    /** A video of at most MOST_VIDEO_SECONDS, trimmed by the browser (see `videoForUpload`); one per Menu Item. */
    addVideo: (itemId: string, video: Blob) =>
      request<EditorVideo>(`${base}/items/${itemId}/video`, { method: "POST", body: video }),
    removeVideo: (itemId: string) => request<void>(`${base}/items/${itemId}/video`, { method: "DELETE" }),
    /** Shows the moment `atSeconds` into the video as its poster, once Khaidai has made it. */
    changePoster: (itemId: string, atSeconds: number) =>
      request<EditorVideo>(`${base}/items/${itemId}/video/poster`, { method: "PUT", body: JSON.stringify({ atSeconds }) }),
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

/** A wrong email, password or code is a rejection (401), not "signed out". */
export const adminSignIn = (email: string, password: string, code: string) =>
  post("/api/admin/sign-in", { email, password, code }, { rejects: [401] });

export const adminSignOut = () => post("/api/admin/sign-out");

/** Who is signed in to the back office on this device; signedOut when nobody is. */
export const getAdminMe = () => request<AdminMe>("/api/admin/me");

/** Adds a Khaidai Admin; the setup link carries the returned token and is for the new Khaidai Admin only. */
export const addAdmin = (email: string) =>
  request<{ setupToken: string }>("/api/admin/admins", { method: "POST", body: JSON.stringify({ email }) });

/** The setup link's account; notFound, in the API's words, when the link has been used or has run out. */
export const getAdminSetup = (setupToken: string) => request<AdminSetup>(adminSetupPath(setupToken));

/** Chooses the new Khaidai Admin's password and proves the authenticator is set up; this also signs in. */
export const finishAdminSetup = (setupToken: string, password: string, code: string) =>
  post(adminSetupPath(setupToken), { password, code });

/** A Restaurant in the back office: `live` is Go live; `offline` says Khaidai Admin has taken it offline. */
export type AdminRestaurant = { slug: string; name: Bilingual; live: boolean; offline: boolean };

/** How much media a Restaurant may upload; lowering a limit keeps the media already there. */
export type MediaLimits = {
  maxPhotosPerMenuItem: number;
  /** Whether each Menu Item may have a video; off until Khaidai Admin turns it on. */
  videoAllowed: boolean;
};

/** The most photos Khaidai Admin can let a Restaurant give each Menu Item. */
export const MOST_PHOTOS_PER_MENU_ITEM = 10;

const mediaLimitsPath = (slug: string) => `/api/admin/restaurants/${encodeURIComponent(slug)}/media-limits`;

export const getMediaLimits = (slug: string) => request<MediaLimits>(mediaLimitsPath(slug));

export const changeMediaLimits = (slug: string, limits: MediaLimits) =>
  request<MediaLimits>(mediaLimitsPath(slug), { method: "PUT", body: JSON.stringify(limits) });

/** Every Restaurant, for Khaidai Admin to open its Menu. */
export const getAdminRestaurants = () => request<AdminRestaurant[]>("/api/admin/restaurants");

/** Creates a Restaurant with its first Owner, who then has 24 hours to choose a PIN. */
export const createRestaurant = (restaurant: NewRestaurant) =>
  request<{ slug: string }>("/api/admin/restaurants", { method: "POST", body: JSON.stringify(restaurant) });

const adminSetupPath = (setupToken: string) => `/api/admin/setup/${encodeURIComponent(setupToken)}`;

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

// ---- The Restaurant's profile, Go live, the Area list and the public page ----

/** One entry of Khaidai Admin's Area list: Dhaka › Dhanmondi. */
export type Area = { id: string; city: Bilingual; name: Bilingual };

/** How people read an Area in a language: "Dhaka › Dhanmondi". */
export const areaLabel = (area: Area, language: Language) =>
  `${inLanguage(area.city, language)} › ${inLanguage(area.name, language)}`;

/** The Area list Restaurants pick from, by city, then by area; anyone may read it. */
export const getAreas = (options?: RequestOptions) => request<Area[]>("/api/areas", {}, options);

/** An Area as Khaidai Admin enters it: city and name, each in English and Bangla. */
export type AreaDraft = { cityEn: string; cityBn: string; nameEn: string; nameBn: string };

export const addArea = (area: AreaDraft) =>
  request<Area>("/api/admin/areas", { method: "POST", body: JSON.stringify(area) });

export const changeArea = (id: string, area: AreaDraft) =>
  request<Area>(`/api/admin/areas/${id}`, { method: "PUT", body: JSON.stringify(area) });

/** Takes an Area off the list; refused while a Restaurant is in it. */
export const removeArea = (id: string) => request<void>(`/api/admin/areas/${id}`, { method: "DELETE" });

/**
 * What Guests read about the Restaurant, as its Owners and Managers set it. The slug is Khaidai Admin's to change;
 * `live` is Go live, and `offline` says Khaidai Admin has taken it offline.
 */
export type RestaurantProfile = {
  name: Bilingual;
  slug: string;
  /** The public link, on the Guest app: khaidai.app/r/<slug>. */
  publicUrl: string;
  areaId: string | null;
  address: string | null;
  phone: string | null;
  openingHours: string | null;
  logoUrl: string | null;
  coverUrl: string | null;
  live: boolean;
  offline: boolean;
  /** Guests find it in the finder while it is live and online; its public link opens either way. */
  listedInFinder: boolean;
};

/** A profile as the Settings screen sends it; blank texts are left out. */
export type ProfileDraft = {
  nameEn: string;
  nameBn: string;
  areaId: string | null;
  address: string | null;
  phone: string | null;
  openingHours: string | null;
};

const PROFILE_PATH = "/api/staff/profile";

export const getProfile = () => request<RestaurantProfile>(PROFILE_PATH);

export const changeProfile = (profile: ProfileDraft) =>
  request<RestaurantProfile>(PROFILE_PATH, { method: "PUT", body: JSON.stringify(profile) });

/** The smallest logo Khaidai takes, so it stays sharp: square, 192 × 192. */
export const LOGO_MIN = { width: 192, height: 192 } as const;

/** The smallest cover photo Khaidai takes: 1200 × 630, the shape link previews show. */
export const COVER_MIN = { width: 1200, height: 630 } as const;

/** Which photo of the public page: the logo or the cover. */
export type ProfilePhotoKind = "logo" | "cover";

/** A logo or cover photo the browser has cropped to its shape and compressed, in place of the one before. */
export const uploadProfilePhoto = (which: ProfilePhotoKind, photo: Blob) =>
  request<RestaurantProfile>(`${PROFILE_PATH}/${which}`, { method: "PUT", body: photo });

export const removeProfilePhoto = (which: ProfilePhotoKind) =>
  request<RestaurantProfile>(`${PROFILE_PATH}/${which}`, { method: "DELETE" });

/** Whether the Restaurant has gone live, and whether Khaidai Admin has taken it offline. */
export type Opening = { live: boolean; offline: boolean };

/** Go live, opening the Restaurant's QR codes and public link to Guests; or back off, to "Opening soon". */
export const setLive = (live: boolean) =>
  request<Opening>("/api/staff/live", { method: "PUT", body: JSON.stringify({ live }) });

const adminRestaurantPath = (slug: string) => `/api/admin/restaurants/${encodeURIComponent(slug)}`;

/** Khaidai Admin takes a Restaurant offline, so Guests see "Opening soon", or brings it back online. */
export const setOffline = (slug: string, offline: boolean) =>
  request<Opening>(`${adminRestaurantPath(slug)}/offline`, { method: "PUT", body: JSON.stringify({ offline }) });

/** Khaidai Admin gives a Restaurant a new slug: its old public link stops working. */
export const changeSlug = (slug: string, newSlug: string) =>
  request<{ slug: string }>(`${adminRestaurantPath(slug)}/slug`, { method: "PUT", body: JSON.stringify({ slug: newSlug }) });

/** A Restaurant's public page, khaidai.app/r/<slug>: its profile above the same Menu as at its Tables. */
export type PublicRestaurant = {
  name: Bilingual;
  slug: string;
  area: Area | null;
  address: string | null;
  phone: string | null;
  openingHours: string | null;
  logoUrl: string | null;
  coverUrl: string | null;
  /** The cover in the shape link previews show, 1200 × 630. */
  previewImageUrl: string | null;
  defaultLanguage: Language;
  categories: MenuCategory[];
};

/**
 * A Restaurant's public page. The Guest app renders it on its server, which passes the API's own `baseUrl`. Before
 * Go live, or while offline, it is rejected with status 503 ("Opening soon").
 */
export const getPublicRestaurant = (slug: string, options?: RequestOptions) =>
  request<PublicRestaurant>(`/api/restaurants/${encodeURIComponent(slug)}`, {}, options);

/** A refusal that means the Restaurant isn't open to Guests yet, or is offline: show "Opening soon". */
export const isOpeningSoon = (outcome: Outcome<unknown>) => outcome.kind === "rejected" && outcome.status === 503;

/** A phone number as a tap-to-call link: "tel:" and its digits, with a leading + kept. */
export const telLink = (phone: string) => `tel:${phone.replace(/[^\d+]/g, "")}`;

// ---- The Restaurant finder ----

/** A Restaurant the finder found; its slug opens its public page, /r/<slug>. */
export type FinderResult = {
  slug: string;
  name: Bilingual;
  area: Area | null;
  /** Its logo, 192 × 192; null for none. */
  logoUrl: string | null;
  /** Its most ordered Popular Menu Item, to help Guests choose; null while none is Popular. */
  topPopularMenuItem: Bilingual | null;
};

/**
 * Finds the Restaurants that are live, online and listed: by name in Bangla or English, best match first (or all,
 * by name, without one), in one Area or in all of them. The Guest app searches on its server, with the API's
 * `baseUrl`.
 */
export const findRestaurants = (
  search: { name?: string; areaId?: string },
  options?: RequestOptions,
) => {
  const query = new URLSearchParams();
  if (search.name) {
    query.set("q", search.name);
  }
  if (search.areaId) {
    query.set("areaId", search.areaId);
  }
  const rest = query.size > 0 ? `?${query}` : "";

  return request<FinderResult[]>(`/api/finder${rest}`, {}, options);
};

/** An Owner or Manager takes the Restaurant out of the finder, or puts it back. */
export const setListedInFinder = (listed: boolean) =>
  request<{ listed: boolean }>("/api/staff/finder-listing", { method: "PUT", body: JSON.stringify({ listed }) });

// ---- Plans, made from a distance ----

/** The most people picking in one Plan, so a leaked link can't be flooded. */
export const MAX_PLAN_PEOPLE = 20;

/** The longest name a Plan may have. */
export const MAX_PLAN_NAME_LENGTH = 60;

/** A pick in a Plan, at today's prices; `onMenu` is false once it is no longer on the Menu, and then counts for nothing. */
export type PlanLine = {
  menuItemId: string;
  optionIds: string[];
  quantity: number;
  name: Bilingual;
  options: Bilingual[];
  unitPricePoisha: number;
  totalPoisha: number;
  onMenu: boolean;
};

/** Someone picking in a Plan; `mine` for this phone's person, and the plain sum of their picks. */
export type PlanPerson = { id: string; name: string; mine: boolean; lines: PlanLine[]; totalPoisha: number };

/** The whole Plan's Bill at today's prices, worked out as a Table's Bill is, without its lines. */
export type PlanEstimate = {
  subtotalPoisha: number;
  serviceChargePercent: number;
  serviceChargePoisha: number;
  vatPercent: number;
  pricesIncludeVat: boolean;
  vatPoisha: number;
  roundingPoisha: number;
  totalPoisha: number;
};

/**
 * A Plan as this phone sees it: its URL `key` and Plan Code, the Restaurant whose Menu it picks from, when it is
 * deleted unless it changes, `me` (null until this phone joins), everyone's picks, its person first, and one
 * Estimated Bill.
 */
export type Plan = {
  key: string;
  code: string;
  name: string;
  restaurant: { name: Bilingual; slug: string };
  availableUntil: string;
  me: string | null;
  people: PlanPerson[];
  estimatedBill: PlanEstimate;
};

/** A pick as a phone sends it: a Menu Item, its Options and how many. */
export type PlanPick = { menuItemId: string; quantity: number; optionIds: string[] };

const planPath = (key: string) => `/api/plans/${encodeURIComponent(key)}`;

/** Starts a Plan at the Restaurant with this phone's Guest as its first person and their first picks, all at once. */
export const startPlan = (slug: string, name: string, me: string, lines: PlanPick[]) =>
  request<Plan>(`/api/restaurants/${encodeURIComponent(slug)}/plans`, {
    method: "POST",
    body: JSON.stringify({ name, me, lines }),
  });

/** A Plan by its URL key; the Guest app reads it on its server too, with the API's `baseUrl`. */
export const getPlan = (key: string, options?: RequestOptions) => request<Plan>(planPath(key), {}, options);

/** Joins the Plan under this display name; rejected (409, limit "PeoplePerPlan") once it has 20 people. */
export const joinPlan = (key: string, name: string) =>
  request<Plan>(`${planPath(key)}/people`, { method: "POST", body: JSON.stringify({ name }) });

/** This phone's picks become these, replacing what it picked before: the last change wins. */
export const changePlanPicks = (key: string, lines: PlanPick[]) =>
  request<Plan>(`${planPath(key)}/picks`, { method: "PUT", body: JSON.stringify({ lines }) });

/**
 * The phone opened the Plan's link: it remembers the Plan, so "Choose Plan" lists it at the Restaurant's Tables. The
 * Plan screen says so once it loads on the phone; reading the Plan (`getPlan`) doesn't, as the server reads it too.
 */
export const openPlan = (key: string) => request<Plan>(`${planPath(key)}/openings`, { method: "POST" });

// ---- Choosing a Plan at the Table, after the Table Code ----

/** A Plan this phone opened for the Restaurant: `items` adds up everyone's quantities. */
export type OpenedPlan = { key: string; name: string; items: number; people: number };

/** The Plans this phone opened for the Table's Restaurant, the one it opened last first; forbidden before the Table Code. */
export const getOpenedPlans = (tableKey: string) => request<OpenedPlan[]>(`${tablePath(tableKey)}/plans`);

/** Why a chosen Plan's line can't be ordered now. */
export type NotOrderableNow = "SoldOut" | "OutsideServingHours";

/**
 * A pick of a chosen Plan, for the chooser's Cart: marked "picked by" `pickedBy`, at today's `unitPricePoisha`.
 * `notOrderable`: a disabled line, never sent and not in the total, until it can be ordered again.
 */
export type ChosenLine = {
  menuItemId: string;
  quantity: number;
  optionIds: string[];
  pickedBy: string;
  name: Bilingual;
  unitPricePoisha: number;
  notOrderable: NotOrderableNow | null;
};

/**
 * What changed since the Plan's picks were made: prices, picks that came in disabled (`availableFrom` "HH:mm" when
 * outside Serving Hours), and picks left out: no longer on the Menu, or their Options changed.
 */
export type PlanChanges = {
  prices: { name: Bilingual; wasPoisha: number; nowPoisha: number }[];
  notOrderable: { name: Bilingual; reason: NotOrderableNow; availableFrom: string | null }[];
  removed: { name: Bilingual; pickedBy: string; because: "NotOnMenu" | "OptionsChanged" }[];
};

export type ChosenPlan = { name: string; lines: ChosenLine[]; changes: PlanChanges };

/**
 * Chooses a Plan at the Table by what the Guest typed or pasted, a Plan Code or a Plan link, or a listed Plan's key.
 * A wrong code is rejected (401) with the tries left, and after 5 the phone waits 5 minutes (423); another
 * Restaurant's Plan is rejected (409) with where it can be chosen. The Plan is not used up.
 */
export const choosePlan = (tableKey: string, plan: string) =>
  request<ChosenPlan>(
    `${tablePath(tableKey)}/plan-choices`,
    { method: "POST", body: JSON.stringify({ plan }) },
    { rejects: [401, 404] },
  );
