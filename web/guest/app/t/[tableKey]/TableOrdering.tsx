"use client";

import { useCallback, useEffect, useMemo, useRef, useState, type FormEvent } from "react";
import {
  askForTheBill,
  callWaiter,
  cancelWaiterCall,
  canOrder,
  copyRound,
  getBill,
  getPaidBill,
  deviceTokenHeaders,
  meTooFromRound,
  picked,
  formatTaka,
  getJoined,
  getTableOrder,
  getTableMessages,
  getWaiterCall,
  guestLimit,
  inLanguage,
  joinTable,
  LIVE_HUB_PATH,
  MAX_NAME_LENGTH,
  MAX_NOTE_LENGTH,
  MAX_LINES_PER_ROUND,
  MAX_PHONES_PER_ORDER,
  MAX_QUANTITY_PER_LINE,
  mirrorDeviceToken,
  mostPicks,
  publishCart,
  ROUND_WAIT_SECONDS,
  sendRound,
  servesLabel,
  spiceLabel,
  TABLE_CODE_LENGTH,
  tableMessageText,
  tagLabel,
  type Bilingual,
  type Bill,
  type CopiedPicks,
  type GuestCart,
  type GuestLimit,
  type Language,
  type LineRequest,
  type MenuItem,
  type MenuVideo,
  type OptionGroup,
  type OrderRound,
  type Outcome,
  type Joined,
  type PaidBill,
  type TableMenu,
  type TableMessage,
  type TableOrder,
  type WaiterCall,
} from "@khaidai/api-client";

/** A Cart line: a Menu Item with its picked Options and note. The same picks and note add up on one line. */
type CartLine = {
  key: string;
  menuItemId: string;
  optionIds: string[];
  note: string | null;
  quantity: number;
};

// rejected: the API refused the Round (its reason, in English, may be shown); overLimit: it hit one of Khaidai's spam
// limits, which the Guest is told in their own language; unreachable: it may not have arrived.
type SendState =
  | { kind: "idle" }
  | { kind: "sending" }
  | { kind: "sent" }
  | { kind: "rejected"; reason: string | null }
  | { kind: "overLimit"; limit: GuestLimit; seconds: number | null }
  | { kind: "unreachable" };

// Whether this phone has joined the Table: unknown until the API says (or can't be reached; sending then tells).
// "paid" once the Bill of the visit it joined was paid: the Order closed, and the phone only shows the paid Bill.
// "removed" when Staff removed the phone from the Order, which it can't rejoin; "moving" while it follows its Order
// to the Table Staff moved it to.
type Seat = "unknown" | "joined" | "needsCode" | "paid" | "removed" | "moving";

/**
 * Where a phone not joined at this Table stands: removed by Staff, or on its way to the Table its Order moved to,
 * with its Cart; otherwise it needs the Table Code.
 */
function seatOrFollow(tableKey: string, joined: Joined): Seat {
  if (joined.movedTo) {
    const kept = localStorage.getItem(cartKey(tableKey));
    if (kept) {
      localStorage.setItem(cartKey(joined.movedTo), kept);
      localStorage.removeItem(cartKey(tableKey));
    }

    location.replace(`/t/${encodeURIComponent(joined.movedTo)}`);

    return "moving";
  }

  return joined.removed ? "removed" : "needsCode";
}

type Tab = "menu" | "order" | "bill";

/** Another Guest's latest pick, shown in a passing strip: "Asha just picked Kacchi Biryani". */
type LatestPick = { guest: string; menuItemId: string; at: number };

type TableOrderingProps = {
  tableKey: string;
  menu: TableMenu;
};

/** The Guest's own choice of language, kept on the phone across visits. */
const LANGUAGE_KEY = "kd_language";

/** The phone's Cart at one Table, kept on the phone so it survives a refresh or a dropped connection. */
const cartKey = (tableKey: string) => `kd_cart:${tableKey}`;

/** How long "Asha just picked …" stays up. */
const PICK_STRIP_MS = 8000;

/** How long the phone waits for picking to settle before it publishes its Cart to the Table. */
const PUBLISH_DELAY_MS = 300;

/** How long a notice about a Round ("Round 1 is Ready") stays up. */
const NOTICE_MS = 8000;

/**
 * A notice about what the Kitchen or Staff did to a Round, told to every phone at the Table; `item` names the item
 * Staff Voided.
 */
type Notice = {
  words: "acceptedNotice" | "etaNotice" | "readyNotice" | "voidedNotice" | "itemVoidedNotice";
  round: number;
  minutes: number | null;
  item?: Bilingual;
  at: number;
};

/** Minutes left of a cooking Round's ETA, `elapsedMs` after it was read; 0 or less once the ETA has run out. */
const minutesLeft = (round: OrderRound, elapsedMs: number) =>
  round.readyInSeconds === null ? 0 : Math.ceil((round.readyInSeconds - elapsedMs / 1000) / 60);

/** A Round's status in words; a cooking Round past its ETA says so instead of counting on. */
function statusWords(round: OrderRound, elapsedMs: number, language: Language, words: Words) {
  const left = minutesLeft(round, elapsedMs);

  return round.status === "Cooking" && left <= 0
    ? words.CookingLate
    : fill(words[round.status], { n: digits(left, language) });
}

/** What changed for the Table between two reads of its Rounds, as a notice; the newest change wins. */
function roundNotice(before: OrderRound[], after: OrderRound[]): Notice | null {
  let notice: Notice | null = null;

  after.forEach((round, index) => {
    const was = before.find((r) => r.id === round.id);
    if (!was) {
      return;
    }

    const at = Date.now();
    const minutes = round.etaMinutes;
    if (round.status === "Cooking" && was.status === "WaitingForKitchen") {
      notice = { words: "acceptedNotice", round: index + 1, minutes, at };
    } else if (round.status === "Cooking" && was.status === "Cooking" && round.etaMinutes !== was.etaMinutes) {
      notice = { words: "etaNotice", round: index + 1, minutes, at };
    } else if (round.status === "Ready" && was.status !== "Ready") {
      notice = { words: "readyNotice", round: index + 1, minutes: null, at };
    } else if (round.status === "Voided" && was.status !== "Voided") {
      notice = { words: "voidedNotice", round: index + 1, minutes: null, at };
    }

    const voided = round.lines.find((l) => l.voided && !was.lines.find((w) => w.id === l.id)?.voided);
    if (voided && round.status !== "Voided") {
      notice = { words: "itemVoidedNotice", round: index + 1, minutes: null, item: voided.name, at };
    }
  });

  return notice;
}

/** Now, by this phone's clock, moving on every `everyMs`: enough for minute countdowns. */
function useNow(everyMs: number) {
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), everyMs);

    return () => clearInterval(timer);
  }, [everyMs]);

  return now;
}

const WORDS = {
  en: {
    table: "Table",
    add: "+ Add",
    back: "← Menu",
    ingredients: "Ingredients",
    photos: "Photos",
    photoOf: "{item}, photo {n} of {count}",
    videoOf: "Video of {item}",
    playVideo: "Play the video, {length}, about {size}",
    hasVideo: "Has a video",
    videoAndPhotos: "Video and photos",
    switchTo: "বাংলা",
    categories: "Categories",
    required: "Required",
    pickUpTo: "Pick up to",
    none: "None",
    note: "Note for the kitchen",
    notePlaceholder: "Such as less oil",
    addToCart: "Add to Cart",
    cart: "Your Cart",
    send: "Send Round to kitchen",
    sending: "Sending…",
    retry: "Retry",
    sent: "Round sent · Waiting for kitchen",
    unreachable: "Not sent. Check your connection and retry.",
    rejected: "Not sent: the kitchen can't take something in your Cart. Change your Cart and send again.",
    tooSoon: "You just sent a Round. Wait {n} seconds, then send again.",
    tooManyLines: "A Round can have up to {n} lines. Send the rest in another Round.",
    tooManyOfOne: "Up to {n} of one item per line. Send more in another Round.",
    tableFull: "{n} phones have joined this Table already. Share a phone with someone at the Table.",
    filters: "Filters",
    vegetarian: "Vegetarian",
    noBeef: "No beef",
    nothingFits: "Nothing on the Menu fits these filters.",
    recommended: "Recommended",
    soldOut: "Sold out today",
    availableFrom: "available from",
    tableCode: "Enter your Table Code",
    askStaff: "Ask Staff for your Table's 4-digit code.",
    codeLabel: "Table Code",
    nameLabel: "Your name",
    namePlaceholder: "So your Table knows your picks",
    join: "Join Table",
    joining: "Checking…",
    wrongCode: "Wrong code. {n} tries left.",
    wrongCodeOneLeft: "Wrong code. 1 try left.",
    lockedOut: "Too many wrong codes. Wait 5 minutes or ask Staff.",
    tabs: "Menu, Order and Bill",
    menuTab: "Menu",
    orderTab: "Order",
    billTab: "Bill",
    justPicked: "{guest} just picked {item}",
    seeTablePicks: "see Table picks →",
    pickedThis: "{guests} picked this",
    meToo: "+ Me too",
    picked: "{n} picked",
    show: "Show ▸",
    hide: "Hide ▾",
    ourOrder: "Table {table} · our Order",
    everyoneSees: "Everyone at this Table sees the same list.",
    pickingNow: "Picking now",
    notSentYet: "Picking · not sent yet",
    sentToKitchen: "Sent to kitchen",
    nothingSent: "Nothing sent yet.",
    round: "Round {n}",
    byYou: "by you",
    by: "by {guest}",
    WaitingForKitchen: "Waiting for kitchen",
    Cooking: "Cooking · ~{n} min",
    CookingLate: "Cooking · taking a little longer",
    Ready: "Ready",
    Voided: "Removed by Staff",
    acceptedNotice: "Round {round} is cooking · ~{n} min",
    etaNotice: "Round {round} has a new ETA · ~{n} min",
    readyNotice: "Round {round} is Ready",
    voidedNotice: "Round {round} was removed by Staff",
    itemVoidedNotice: "{item} was removed by Staff",
    byStaff: "by Staff",
    removedByStaff: "removed by Staff",
    copyPicks: "Copy {guest}'s picks to my Cart",
    copyMyPicks: "Copy my picks to my Cart",
    copyStaffPicks: "Copy these picks to my Cart",
    copied: "Added to your Cart. Change anything before you send.",
    skipped: "Not added: {items}.",
    skippedVoided: "{item} (removed by Staff)",
    skippedSoldOut: "{item} (sold out)",
    skippedNotOrderable: "{item} (can't be ordered now)",
    copyFailed: "Couldn't copy. Check your connection and try again.",
    alreadyOrdered: "Your Table has already ordered {n}× of this.",
    billLater: "The Bill will show here as your Table orders.",
    billEveryone: "Everyone at this Table sees the same Bill.",
    subtotal: "Subtotal",
    serviceCharge: "Service charge {n}%",
    vat: "VAT {n}%",
    vatIncluded: "VAT {n}% (included in prices)",
    rounding: "Rounding",
    total: "Total",
    askForBill: "Ask for the Bill",
    asking: "Asking…",
    askFailed: "Couldn't ask. Check your connection and try again.",
    staffComing: "Staff are coming with your Bill",
    callWaiter: "Call Waiter",
    waiterCalledBy: "Waiter called by {guest}",
    waiterComing: "A waiter is coming",
    cancelCall: "Cancel call",
    callFailed: "Couldn't call. Check your connection and try again.",
    callTooSoon: "A waiter is coming. You can call again a minute after Staff answered.",
    fromRestaurant: "from the Restaurant",
    closeMessage: "Close message",
    payAtCounter: "Pay at the counter in cash or by card. You can still order more until it's paid.",
    paidThanks: "Paid, thank you",
    billNumber: "Bill No. {n}",
    restaurantBin: "BIN {bin}",
    vatChallan: "VAT challan {n}",
    buyer: "Buyer: {name} · BIN {bin}",
    lineVat: "{price} each before VAT · VAT {rate}% {vat} · {total} with VAT",
    paidCash: "Cash",
    paidCard: "Card",
    orderAgain: "To order again, scan the QR code and enter your Table's new Table Code.",
    discount: "Discount",
    removedPhone: "Staff removed this phone from the Table's Order. Ask Staff if this is a mistake.",
  },
  bn: {
    table: "টেবিল",
    add: "+ যোগ করুন",
    back: "← মেনু",
    ingredients: "উপকরণ",
    photos: "ছবি",
    photoOf: "{item}, {count}টির মধ্যে {n} নম্বর ছবি",
    videoOf: "{item}-এর ভিডিও",
    playVideo: "ভিডিও চালান, {length}, প্রায় {size}",
    hasVideo: "ভিডিও আছে",
    videoAndPhotos: "ভিডিও ও ছবি",
    switchTo: "English",
    categories: "ক্যাটাগরি",
    required: "আবশ্যক",
    pickUpTo: "সর্বোচ্চ বাছুন",
    none: "কিছু না",
    note: "রান্নাঘরের জন্য নোট",
    notePlaceholder: "যেমন কম তেল",
    addToCart: "কার্টে যোগ করুন",
    cart: "আপনার কার্ট",
    send: "রান্নাঘরে পাঠান",
    sending: "পাঠানো হচ্ছে…",
    retry: "আবার চেষ্টা করুন",
    sent: "পাঠানো হয়েছে · রান্নাঘরের অপেক্ষায়",
    unreachable: "পাঠানো যায়নি। সংযোগ দেখে আবার চেষ্টা করুন।",
    rejected: "পাঠানো যায়নি: কার্টের কিছু রান্নাঘর এখন নিতে পারছে না। কার্ট বদলে আবার পাঠান।",
    tooSoon: "আপনি এইমাত্র একটি রাউন্ড পাঠিয়েছেন। {n} সেকেন্ড অপেক্ষা করে আবার পাঠান।",
    tooManyLines: "একটি রাউন্ডে সর্বোচ্চ {n}টি লাইন থাকতে পারে। বাকিগুলো আরেকটি রাউন্ডে পাঠান।",
    tooManyOfOne: "এক লাইনে একটি আইটেম সর্বোচ্চ {n}টি। আরও লাগলে আরেকটি রাউন্ডে পাঠান।",
    tableFull: "এই টেবিলে ইতিমধ্যে {n}টি ফোন যোগ দিয়েছে। টেবিলের কারও সাথে একটি ফোন শেয়ার করুন।",
    filters: "ফিল্টার",
    vegetarian: "নিরামিষ",
    noBeef: "গরুর মাংস ছাড়া",
    nothingFits: "এই ফিল্টারে মেনুতে কিছু নেই।",
    recommended: "প্রস্তাবিত",
    soldOut: "আজ শেষ",
    availableFrom: "পাওয়া যাবে",
    tableCode: "আপনার টেবিল কোড দিন",
    askStaff: "টেবিলের ৪ সংখ্যার কোডের জন্য স্টাফকে জিজ্ঞাসা করুন।",
    codeLabel: "টেবিল কোড",
    nameLabel: "আপনার নাম",
    namePlaceholder: "যাতে টেবিলের সবাই আপনার পছন্দ বোঝে",
    join: "টেবিলে যোগ দিন",
    joining: "দেখা হচ্ছে…",
    wrongCode: "ভুল কোড। আর {n} বার চেষ্টা করা যাবে।",
    wrongCodeOneLeft: "ভুল কোড। আর ১ বার চেষ্টা করা যাবে।",
    lockedOut: "অনেকবার ভুল কোড দেওয়া হয়েছে। ৫ মিনিট অপেক্ষা করুন বা স্টাফকে জিজ্ঞাসা করুন।",
    tabs: "মেনু, অর্ডার ও বিল",
    menuTab: "মেনু",
    orderTab: "অর্ডার",
    billTab: "বিল",
    justPicked: "{guest} এইমাত্র {item} বাছলেন",
    seeTablePicks: "টেবিলের পছন্দ দেখুন →",
    pickedThis: "{guests} এটি বেছেছেন",
    meToo: "+ আমিও",
    picked: "{n}টি বাছা হয়েছে",
    show: "দেখুন ▸",
    hide: "লুকান ▾",
    ourOrder: "টেবিল {table} · আমাদের অর্ডার",
    everyoneSees: "এই টেবিলের সবাই একই তালিকা দেখে।",
    pickingNow: "এখন বাছা হচ্ছে",
    notSentYet: "বাছা হচ্ছে · এখনো পাঠানো হয়নি",
    sentToKitchen: "রান্নাঘরে পাঠানো হয়েছে",
    nothingSent: "এখনো কিছু পাঠানো হয়নি।",
    round: "রাউন্ড {n}",
    byYou: "আপনি পাঠিয়েছেন",
    by: "{guest} পাঠিয়েছেন",
    WaitingForKitchen: "রান্নাঘরের অপেক্ষায়",
    Cooking: "রান্না হচ্ছে · ~{n} মিনিট",
    CookingLate: "রান্না হচ্ছে · একটু বেশি সময় লাগছে",
    Ready: "তৈরি",
    Voided: "স্টাফ সরিয়ে দিয়েছেন",
    acceptedNotice: "রাউন্ড {round} রান্না হচ্ছে · ~{n} মিনিট",
    etaNotice: "রাউন্ড {round}-এর নতুন সময় · ~{n} মিনিট",
    readyNotice: "রাউন্ড {round} তৈরি",
    voidedNotice: "রাউন্ড {round} স্টাফ সরিয়ে দিয়েছেন",
    itemVoidedNotice: "{item} স্টাফ সরিয়ে দিয়েছেন",
    byStaff: "স্টাফ পাঠিয়েছেন",
    removedByStaff: "স্টাফ সরিয়ে দিয়েছেন",
    copyPicks: "{guest}-এর পছন্দ আমার কার্টে নিন",
    copyMyPicks: "আমার পছন্দ আবার কার্টে নিন",
    copyStaffPicks: "এই পছন্দগুলো আমার কার্টে নিন",
    copied: "আপনার কার্টে যোগ হয়েছে। পাঠানোর আগে বদলাতে পারেন।",
    skipped: "যোগ হয়নি: {items}।",
    skippedVoided: "{item} (স্টাফ সরিয়ে দিয়েছেন)",
    skippedSoldOut: "{item} (আজ শেষ)",
    skippedNotOrderable: "{item} (এখন অর্ডার করা যাবে না)",
    copyFailed: "নেওয়া যায়নি। সংযোগ দেখে আবার চেষ্টা করুন।",
    alreadyOrdered: "আপনার টেবিল এটি আগেই {n}টি অর্ডার করেছে।",
    billLater: "আপনার টেবিল অর্ডার করলে বিল এখানে দেখা যাবে।",
    billEveryone: "এই টেবিলের সবাই একই বিল দেখে।",
    subtotal: "উপমোট",
    serviceCharge: "সার্ভিস চার্জ {n}%",
    vat: "ভ্যাট {n}%",
    vatIncluded: "ভ্যাট {n}% (দামের মধ্যে ধরা)",
    rounding: "রাউন্ডিং",
    total: "মোট",
    askForBill: "বিল চান",
    asking: "চাওয়া হচ্ছে…",
    askFailed: "চাওয়া যায়নি। সংযোগ দেখে আবার চেষ্টা করুন।",
    staffComing: "স্টাফ আপনার বিল নিয়ে আসছেন",
    callWaiter: "ওয়েটার ডাকুন",
    waiterCalledBy: "{guest} ওয়েটার ডেকেছেন",
    waiterComing: "একজন ওয়েটার আসছেন",
    cancelCall: "ডাক বাতিল করুন",
    callFailed: "ডাকা যায়নি। সংযোগ দেখে আবার চেষ্টা করুন।",
    callTooSoon: "একজন ওয়েটার আসছেন। স্টাফ সাড়া দেওয়ার এক মিনিট পরে আবার ডাকতে পারবেন।",
    fromRestaurant: "রেস্টুরেন্ট থেকে",
    closeMessage: "বার্তা বন্ধ করুন",
    payAtCounter: "কাউন্টারে নগদ বা কার্ডে পরিশোধ করুন। পরিশোধের আগ পর্যন্ত আরও অর্ডার করতে পারেন।",
    paidThanks: "পরিশোধ হয়েছে, ধন্যবাদ",
    billNumber: "বিল নং {n}",
    restaurantBin: "বিআইএন {bin}",
    vatChallan: "ভ্যাট চালান {n}",
    buyer: "ক্রেতা: {name} · বিআইএন {bin}",
    lineVat: "প্রতিটি ভ্যাট ছাড়া {price} · ভ্যাট {rate}% {vat} · ভ্যাটসহ {total}",
    paidCash: "নগদ",
    paidCard: "কার্ড",
    orderAgain: "আবার অর্ডার করতে QR কোড স্ক্যান করে আপনার টেবিলের নতুন টেবিল কোড দিন।",
    discount: "ছাড়",
    removedPhone: "স্টাফ এই ফোনটি টেবিলের অর্ডার থেকে সরিয়ে দিয়েছেন। ভুল হলে স্টাফকে বলুন।",
  },
} satisfies Record<Language, Record<string, string>>;

type Words = (typeof WORDS)[Language];

/** What the Guest has asked to see: only Vegetarian Menu Items, only those without beef, or both. */
type Filters = { vegetarian: boolean; noBeef: boolean };

const fits = (item: MenuItem, filters: Filters) =>
  (!filters.vegetarian || item.tags.includes("Vegetarian")) && (!filters.noBeef || !item.tags.includes("ContainsBeef"));

const toBanglaDigits = (text: string) => text.replace(/[0-9]/g, (d) => "০১২৩৪৫৬৭৮৯"[Number(d)]);

/** A number as the Guest reads it: Bangla digits in Bangla. */
const digits = (n: number, language: Language) => (language === "bn" ? toBanglaDigits(String(n)) : String(n));

/** Words with their {placeholders} filled in. */
const fill = (text: string, values: Record<string, string>) =>
  text.replace(/\{(\w+)\}/g, (_, name: string) => values[name] ?? "");

/** What a Guest who hit one of Khaidai's spam limits is told; `seconds` is how long to wait, for a Round too soon. */
const limitWords = (limit: GuestLimit, seconds: number | null, language: Language, words: Words) => {
  const said: Record<GuestLimit, [text: string, n: number]> = {
    RoundsPerPhone: [words.tooSoon, seconds ?? ROUND_WAIT_SECONDS],
    LinesPerRound: [words.tooManyLines, MAX_LINES_PER_ROUND],
    QuantityPerLine: [words.tooManyOfOne, MAX_QUANTITY_PER_LINE],
    PhonesPerOrder: [words.tableFull, MAX_PHONES_PER_ORDER],
  };
  const [text, n] = said[limit];

  return fill(text, { n: digits(n, language) });
};

/** Why a Menu Item can't be added now, "Sold out today" or "available from 7:00"; null when it can. */
function whyNotOrderable(item: MenuItem, language: Language, words: Words): string | null {
  if (item.soldOut) {
    return words.soldOut;
  }

  if (item.availableFrom === null) {
    return null;
  }

  const time = item.availableFrom.replace(/^0(?=\d:)/, "");

  return language === "bn" ? `${toBanglaDigits(time)} থেকে ${words.availableFrom}` : `${words.availableFrom} ${time}`;
}

/** A Menu Item's badges and tags, the same on its Menu row and its detail page. */
function Labels({ item, language, words }: { item: MenuItem; language: Language; words: Words }) {
  const spice = spiceLabel(item.spiceLevel, language);
  if (!item.recommended && item.tags.length === 0 && spice === null) {
    return null;
  }

  return (
    <span className="labels">
      {item.recommended && <span className="badge">★ {words.recommended}</span>}
      {item.tags.map((tag) => (
        <span key={tag} className={`tag ${tag}`}>
          {tagLabel(tag, language)}
        </span>
      ))}
      {spice && <span className="tag spice">{spice}</span>}
    </span>
  );
}

/** The first letters of a name's first two words, "ML" for Mango Lassi; whole letters, Bangla ones too. */
const initials = (name: string) =>
  name
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((word) => Array.from(word)[0].toLocaleUpperCase())
    .join("");

/**
 * A Menu Item's thumbnail on its Menu row: its first photo, loaded only as it scrolls near, or else its initials on
 * its Category's colour. Either way it only shows what the row says in words, so screen readers skip it. A ▶ on it
 * says the Menu Item has a video, which screen readers do read.
 */
function Thumbnail({ item, name, colour, words }: { item: MenuItem; name: string; colour: string; words: Words }) {
  const photo = item.photos[0];

  return (
    <span className="thumb-box">
      {photo ? (
        <img
          className="thumb"
          src={photo.thumbnailUrl}
          alt=""
          width={88}
          height={66}
          loading="lazy"
          decoding="async"
          data-testid="thumbnail"
        />
      ) : (
        <span className="thumb initials" style={{ background: colour }} aria-hidden="true" data-testid="initials">
          {initials(name)}
        </span>
      )}
      {item.video && (
        <span className="has-video" role="img" aria-label={words.hasVideo}>
          ▶
        </span>
      )}
    </span>
  );
}

/** A length as a video player shows it: "0:12". */
const videoLength = (seconds: number, language: Language) => {
  const whole = Math.round(seconds);
  return digits(Math.floor(whole / 60), language) + ":" + digits(whole % 60, language).padStart(2, language === "bn" ? "০" : "0");
};

/** Roughly how much a Guest downloads: "850 KB", "1.4 MB". */
const roughSize = (bytes: number, language: Language) =>
  bytes < 1_000_000
    ? `${digits(Math.max(1, Math.round(bytes / 1000)), language)} KB`
    : `${language === "bn" ? toBanglaDigits((bytes / 1_000_000).toFixed(1)) : (bytes / 1_000_000).toFixed(1)} MB`;

/**
 * Whether this phone says it is on a fast connection, with data saving off: then a video plays in its larger size.
 * Phones that don't say get the smaller one, kind to mobile data.
 */
function onFastConnection() {
  const connection = (navigator as Navigator & { connection?: { effectiveType?: string; saveData?: boolean } }).connection;
  return connection?.effectiveType === "4g" && !connection.saveData;
}

/**
 * A Menu Item's video, first in its gallery. It never plays or downloads by itself: its poster shows how long it is
 * and about how much it costs to watch, and it starts, muted, only when the Guest taps. The smaller size is the
 * default; a phone on a fast connection plays the larger.
 */
function GalleryVideo({ video, name, language, words }: { video: MenuVideo; name: string; language: Language; words: Words }) {
  const player = useRef<HTMLVideoElement>(null);
  const [started, setStarted] = useState(false);
  const [file, setFile] = useState(video.small);

  // Read after the page appears, since the server can't know the phone's connection.
  useEffect(() => setFile(onFastConnection() ? video.large : video.small), [video]);

  const play = () => {
    const element = player.current;
    if (!element) {
      return;
    }

    // React sets `muted` as a property only after the first render, so set it here too before playing.
    element.muted = true;
    setStarted(true);
    void element.play();
  };

  return (
    <div className="gallery-video">
      <video
        ref={player}
        src={file.url}
        poster={video.posterUrl}
        width={file.width}
        height={file.height}
        preload="none"
        muted
        playsInline
        controls={started}
        aria-label={fill(words.videoOf, { item: name })}
      />
      {!started && (
        <button
          type="button"
          className="play"
          onClick={play}
          aria-label={fill(words.playVideo, { length: videoLength(video.seconds, language), size: roughSize(file.bytes, language) })}
        >
          <span className="triangle">▶</span>
          <span className="about">
            {videoLength(video.seconds, language)} · ~{roughSize(file.bytes, language)}
          </span>
        </button>
      )}
    </div>
  );
}

/**
 * A Menu Item's video and photos on its detail page, swiped through one at a time; the browser does the swiping.
 * The video comes first.
 */
function Gallery({ item, name, language, words }: { item: MenuItem; name: string; language: Language; words: Words }) {
  if (item.photos.length === 0 && !item.video) {
    return null;
  }

  const count = digits(item.photos.length, language);

  return (
    <div className="gallery" role="region" aria-label={item.video ? words.videoAndPhotos : words.photos} tabIndex={0}>
      {item.video && <GalleryVideo video={item.video} name={name} language={language} words={words} />}
      {item.photos.map((photo, i) => (
        <img
          key={photo.largeUrl}
          src={photo.largeUrl}
          alt={fill(words.photoOf, { item: name, n: digits(i + 1, language), count })}
          width={960}
          height={720}
          loading={i === 0 ? "eager" : "lazy"}
          decoding="async"
        />
      ))}
    </div>
  );
}

const lineKey = (menuItemId: string, optionIds: string[], note: string | null) =>
  JSON.stringify([menuItemId, [...optionIds].sort(), note ?? ""]);

/** How many of each Menu Item a Cart holds, whatever its Options. */
const countByItem = (lines: { menuItemId: string; quantity: number }[]) =>
  lines.reduce((counts, l) => counts.set(l.menuItemId, (counts.get(l.menuItemId) ?? 0) + l.quantity), new Map<string, number>());

/** The other Guests' newest pick between two loads of the Table's Order: a Menu Item more of which is in their Cart. */
function newestPick(before: GuestCart[], after: GuestCart[]): Omit<LatestPick, "at"> | null {
  for (const cart of after) {
    const had = countByItem(before.find((c) => c.guestId === cart.guestId)?.lines ?? []);
    for (const [menuItemId, quantity] of countByItem(cart.lines)) {
      if (quantity > (had.get(menuItemId) ?? 0)) {
        return { guest: cart.guest, menuItemId };
      }
    }
  }

  return null;
}

/** The Cart this phone kept for the Table, or an empty one. */
function keptCart(tableKey: string): CartLine[] {
  try {
    const kept = JSON.parse(localStorage.getItem(cartKey(tableKey)) ?? "[]") as CartLine[];

    return Array.isArray(kept) ? kept : [];
  } catch {
    return [];
  }
}

const toRequest = ({ menuItemId, quantity, optionIds, note }: CartLine): LineRequest => ({ menuItemId, quantity, optionIds, note });

export function TableOrdering({ tableKey, menu }: TableOrderingProps) {
  const [language, setLanguage] = useState<Language>(menu.defaultLanguage);
  const [cart, setCart] = useState<CartLine[]>([]);
  const [cartKept, setCartKept] = useState(false);
  const [state, setState] = useState<SendState>({ kind: "idle" });
  const [openItemId, setOpenItemId] = useState<string | null>(null);
  const [filters, setFilters] = useState<Filters>({ vegetarian: false, noBeef: false });
  const [tab, setTab] = useState<Tab>("menu");
  const [order, setOrder] = useState<TableOrder | null>(null);
  const [bill, setBill] = useState<Bill | null>(null);
  const [paidBill, setPaidBill] = useState<PaidBill | null>(null);
  const [waiterCall, setWaiterCall] = useState<WaiterCall | null>(null);
  const [calling, setCalling] = useState(false);
  const [callProblem, setCallProblem] = useState<string | null>(null);
  // The Restaurant's messages to the Table, and the newest one that came while this phone watched, as a banner.
  const [messages, setMessages] = useState<TableMessage[]>([]);
  const [banner, setBanner] = useState<TableMessage | null>(null);
  const [latestPick, setLatestPick] = useState<LatestPick | null>(null);
  const [notice, setNotice] = useState<Notice | null>(null);
  // What copying from a sent Round did: added to the Cart, and what it left out.
  const [copyNote, setCopyNote] = useState<string | null>(null);
  const [orderReadAt, setOrderReadAt] = useState(0);
  const now = useNow(10_000);

  // The id of a Round that hasn't been confirmed yet; reused on Retry so the kitchen gets it once.
  const [pendingRoundId, setPendingRoundId] = useState<string | null>(null);

  const items = useMemo(() => new Map(menu.categories.flatMap((c) => c.items).map((i) => [i.id, i])), [menu]);
  const openItem = (openItemId && items.get(openItemId)) || null;
  const words = WORDS[language];
  const t = (text: Bilingual) => inLanguage(text, language);

  const [seat, setSeat] = useState<Seat>("unknown");

  // Gives this phone its device token (httpOnly cookie) and mirrors it in local storage, then asks whether it has
  // joined the Table already: after a refresh or a dropped connection it stays joined, without the code again.
  useEffect(() => {
    void mirrorDeviceToken().then(async () => {
      const joined = await getJoined(tableKey);
      if (joined.kind === "ok") {
        setSeat(joined.value.joined ? "joined" : seatOrFollow(tableKey, joined.value));
      }
    });
  }, [tableKey]);

  // Not joined here (any more): Staff removed the phone, or moved its Order to another Table, which it follows.
  const whereNow = useCallback(async () => {
    const joined = await getJoined(tableKey);

    return joined.kind === "ok" ? seatOrFollow(tableKey, joined.value) : "needsCode";
  }, [tableKey]);

  // The Cart lives on the phone: back after a refresh, and kept as it changes.
  useEffect(() => {
    setCart(keptCart(tableKey));
    setCartKept(true);
  }, [tableKey]);

  useEffect(() => {
    if (cartKept) {
      localStorage.setItem(cartKey(tableKey), JSON.stringify(cart));
    }
  }, [cart, cartKept, tableKey]);

  // The rest of the Table sees the Cart as it changes; only this phone publishes it, once picking settles. While a
  // Round is sending, the Cart is on its way to the kitchen, and the Round takes its place for the Table.
  const sending = state.kind === "sending";
  const latestCart = useRef(cart);
  latestCart.current = cart;
  const republish = useCallback(() => void publishCart(tableKey, latestCart.current.map(toRequest)), [tableKey]);

  useEffect(() => {
    if (!cartKept || seat !== "joined" || sending) {
      return;
    }

    const publish = setTimeout(republish, PUBLISH_DELAY_MS);

    return () => clearTimeout(publish);
  }, [cart, cartKept, seat, sending, republish]);

  // The Table's shared Order, reloaded on every hint; the others' newest pick shows for a moment. Hints come in
  // bursts, so only the newest reload counts: an older answer arriving late never undoes a newer one.
  const previousCarts = useRef<GuestCart[] | null>(null);
  const previousRounds = useRef<OrderRound[] | null>(null);
  const previousMessages = useRef<TableMessage[] | null>(null);
  const reloads = useRef(0);
  const reloadOrder = useCallback(async () => {
    const reload = ++reloads.current;
    // The Bill follows the Order: every Round, Void and request for it changes both. The Waiter Call and the
    // Restaurant's messages share the Table's hint too.
    const [loaded, billLoaded, callLoaded, messagesLoaded] = await Promise.all([
      getTableOrder(tableKey),
      getBill(tableKey),
      getWaiterCall(tableKey),
      getTableMessages(tableKey),
    ]);
    if (reload !== reloads.current) {
      return;
    }

    if (billLoaded.kind === "ok") {
      setBill(billLoaded.value);
    }

    if (callLoaded.kind === "ok") {
      setWaiterCall(callLoaded.value);
    }

    if (messagesLoaded.kind === "ok") {
      // A message that arrived since the last read shows as a banner; those from before the page opened stay in the
      // Order tab's timeline only.
      const seen = previousMessages.current;
      const arrived = seen && messagesLoaded.value.filter((m) => !seen.some((s) => s.id === m.id)).at(-1);
      previousMessages.current = messagesLoaded.value;
      setMessages(messagesLoaded.value);
      if (arrived) {
        setBanner(arrived);
      }
    }

    if (loaded.kind === "forbidden") {
      // The phone's link to the Table ended: if its visit's Bill was paid, it keeps that Bill until it leaves the
      // page; otherwise it needs the Table Code (again).
      const paid = await getPaidBill(tableKey);
      if (reload !== reloads.current) {
        return;
      }

      if (paid.kind === "ok") {
        setPaidBill(paid.value);
        setCart([]);
        setSeat("paid");
      } else {
        const seat = await whereNow();
        if (reload === reloads.current) {
          setSeat(seat);
        }
      }

      return;
    }

    if (loaded.kind !== "ok") {
      return;
    }

    const pick = previousCarts.current && newestPick(previousCarts.current, loaded.value.carts);
    previousCarts.current = loaded.value.carts;
    if (pick) {
      setLatestPick({ ...pick, at: Date.now() });
    }

    // What the Kitchen did since the last read: Accepted, a new ETA, Ready, or removed.
    const told = previousRounds.current && roundNotice(previousRounds.current, loaded.value.rounds);
    previousRounds.current = loaded.value.rounds;
    if (told) {
      setNotice(told);
    }

    setOrder(loaded.value);
    setOrderReadAt(Date.now());
  }, [tableKey, whereNow]);

  useEffect(() => {
    if (!latestPick) {
      return;
    }

    const hide = setTimeout(() => setLatestPick(null), PICK_STRIP_MS);

    return () => clearTimeout(hide);
  }, [latestPick]);

  useEffect(() => {
    if (!notice) {
      return;
    }

    const hide = setTimeout(() => setNotice(null), NOTICE_MS);

    return () => clearTimeout(hide);
  }, [notice]);

  // "A waiter is coming" lasts until the Table may call again; then the bell is back, without waiting for a hint.
  const callAgainAt = waiterCall?.status === "Coming" ? Date.parse(waiterCall.callAgainAt) : null;
  useEffect(() => {
    if (callAgainAt === null) {
      return;
    }

    const back = setTimeout(() => void reloadOrder(), Math.max(0, callAgainAt - Date.now()) + 500);

    return () => clearTimeout(back);
  }, [callAgainAt, reloadOrder]);

  useEffect(() => {
    if (!callProblem) {
      return;
    }

    const hide = setTimeout(() => setCallProblem(null), NOTICE_MS);

    return () => clearTimeout(hide);
  }, [callProblem]);

  useEffect(() => {
    if (!copyNote) {
      return;
    }

    const hide = setTimeout(() => setCopyNote(null), NOTICE_MS);

    return () => clearTimeout(hide);
  }, [copyNote]);

  // Live updates: the hub only says the Table's Order changed; the phone reloads it, also on every (re)connect,
  // when it publishes its Cart again too, should a publish have been lost while it was away. The live client loads
  // after the first screen, so it never weighs on it.
  useEffect(() => {
    if (seat !== "joined") {
      return;
    }

    let disposed = false;
    let stop = () => {};

    void reloadOrder();
    void import("@microsoft/signalr").then(({ HubConnectionBuilder, HubConnectionState }) => {
      if (disposed) {
        return;
      }

      const hub = new HubConnectionBuilder()
        .withUrl(LIVE_HUB_PATH, { headers: deviceTokenHeaders() })
        .withAutomaticReconnect()
        .build();

      const watch = async () => {
        await hub.invoke("WatchTable", tableKey);
        if (!disposed) {
          void reloadOrder();
        }
      };
      const rewatch = async () => {
        await watch();
        if (!disposed) {
          republish();
        }
      };

      hub.on("changed", () => !disposed && void reloadOrder());
      hub.onreconnected(() => void rewatch().catch(() => {}));
      hub.start().then(watch).catch(() => {});

      stop = () => {
        if (hub.state !== HubConnectionState.Disconnected) {
          void hub.stop();
        }
      };
    });

    return () => {
      disposed = true;
      stop();
    };
  }, [seat, tableKey, reloadOrder, republish]);

  // After the first render, so the server's HTML (in the Restaurant's default language) matches.
  useEffect(() => {
    const chosenLanguage = localStorage.getItem(LANGUAGE_KEY);
    if (chosenLanguage === "en" || chosenLanguage === "bn") {
      setLanguage(chosenLanguage);
    }
  }, []);

  // A Menu Item's detail page is a step in the phone's history, so Back returns to the Menu.
  useEffect(() => {
    const onBack = () => setOpenItemId(new URLSearchParams(location.search).get("item"));
    onBack();
    addEventListener("popstate", onBack);

    return () => removeEventListener("popstate", onBack);
  }, []);

  useEffect(() => {
    document.documentElement.lang = language;
  }, [language]);

  const switchLanguage = () => {
    const next: Language = language === "en" ? "bn" : "en";
    localStorage.setItem(LANGUAGE_KEY, next);
    setLanguage(next);
  };

  const openDetail = (id: string) => {
    history.pushState(null, "", `?item=${encodeURIComponent(id)}`);
    setOpenItemId(id);
    setTab("menu");
    scrollTo(0, 0);
  };

  const showTab = (next: Tab) => {
    if (openItemId) {
      history.back();
    }

    setTab(next);
    scrollTo(0, 0);
  };

  const unitPrice = (line: CartLine) => {
    const item = items.get(line.menuItemId);

    return item ? picked(item, line.optionIds).unitPricePoisha : 0;
  };

  // The Menu as filtered: a Category left with nothing that fits isn't shown.
  const shown = menu.categories
    .map((category) => ({ category, items: category.items.filter((item) => fits(item, filters)) }))
    .filter(({ items }) => items.length > 0);

  const count = cart.reduce((sum, l) => sum + l.quantity, 0);
  const total = cart.reduce((sum, l) => sum + unitPrice(l) * l.quantity, 0);

  const others = order?.carts ?? [];
  const rounds = order?.rounds ?? [];

  /** Who else at the Table has a Menu Item in their Cart. */
  const pickedBy = (menuItemId: string) =>
    [...new Set(others.filter((c) => c.lines.some((l) => l.menuItemId === menuItemId)).map((c) => c.guest))];

  /** How many of a Menu Item the Table's Rounds hold already; a Round or an item Staff removed holds none. */
  const alreadyOrdered = (menuItemId: string) =>
    rounds
      .filter((r) => r.status !== "Voided")
      .flatMap((r) => r.lines)
      .filter((l) => l.menuItemId === menuItemId && !l.voided)
      .reduce((sum, l) => sum + l.quantity, 0);

  /** Adds `delta` to the line with these picks and note, starting it if it isn't in the Cart yet. */
  const changeLine = (menuItemId: string, optionIds: string[], note: string | null, delta: number) => {
    setState({ kind: "idle" });
    setPendingRoundId(null);

    const key = lineKey(menuItemId, optionIds, note);
    setCart((current) => {
      const line = current.find((l) => l.key === key);
      // A line stops at the most a Guest may send of it, however it is added to.
      const quantity = Math.min((line?.quantity ?? 0) + delta, MAX_QUANTITY_PER_LINE);
      const next = line
        ? current.map((l) => (l.key === key ? { ...l, quantity } : l))
        : [...current, { key, menuItemId, optionIds, note, quantity }];

      return next.filter((l) => l.quantity > 0);
    });
  };

  /** "Me too": another Guest's unsent pick, with its Options, into this phone's Cart; their note stays theirs. */
  const meToo = (line: LineRequest) => changeLine(line.menuItemId, line.optionIds, null, 1);

  /**
   * Copying from a sent Round ("+ Me too" on a line, or a whole Round): the server says what can be ordered now, it
   * goes into this phone's Cart, and the Guest lands back on the Menu, told what was left out.
   */
  const copyFromRound = async (copying: Promise<Outcome<CopiedPicks>>) => {
    const outcome = await copying;
    if (outcome.kind !== "ok") {
      setCopyNote(words.copyFailed);
      return;
    }

    const { lines, skipped } = outcome.value;
    lines.forEach((l) => changeLine(l.menuItemId, l.optionIds, l.note, l.quantity));
    const left = skipped
      .map((s) => fill(words[`skipped${s.reason}`], { item: t(s.name) }))
      .join(", ");
    setCopyNote([lines.length > 0 ? words.copied : "", left ? fill(words.skipped, { items: left }) : ""].filter(Boolean).join(" "));
    showTab("menu");
  };

  const send = async () => {
    const roundId = pendingRoundId ?? crypto.randomUUID();
    setPendingRoundId(roundId);
    setState({ kind: "sending" });

    const outcome = await sendRound(tableKey, roundId, cart.map(toRequest));

    switch (outcome.kind) {
      case "ok":
        setCart([]);
        setPendingRoundId(null);
        setState({ kind: "sent" });
        void reloadOrder();
        break;
      case "unreachable":
        // It may have arrived: Retry sends the same id, so the kitchen gets it once.
        setState({ kind: "unreachable" });
        break;
      case "forbidden":
        // The phone hasn't joined this visit (or the visit moved on): the Cart waits for the Table Code, or goes with
        // the Order to the Table Staff moved it to.
        setPendingRoundId(null);
        setState({ kind: "idle" });
        setSeat(await whereNow());
        break;
      default: {
        // Refused: sending the same Cart again won't help, and a changed Cart is a new Round. The Cart stays, so a
        // Guest told to wait, or to split their Round, sends it again as it is or once they've changed it.
        setPendingRoundId(null);
        const limit = outcome.kind === "rejected" ? guestLimit(outcome.limit) : null;
        setState(
          outcome.kind === "rejected" && limit
            ? { kind: "overLimit", limit, seconds: outcome.retryAfterSeconds }
            : { kind: "rejected", reason: "message" in outcome ? outcome.message : null },
        );
      }
    }
  };

  const sendLabel =
    state.kind === "sending"
      ? words.sending
      : state.kind === "unreachable"
        ? words.retry
        : `${words.send} · ${count} · ${formatTaka(total)}`;

  /** A Menu row's control: a plain Menu Item is added in place; one with Option Groups opens to ask them. */
  const rowControl = (item: MenuItem) => {
    const whyNot = whyNotOrderable(item, language, words);
    if (whyNot) {
      return <span className="why-not">{whyNot}</span>;
    }

    if (item.optionGroups.length > 0) {
      return (
        <button className="add" aria-label={`Add ${t(item.name)}`} onClick={() => openDetail(item.id)}>
          {words.add}
        </button>
      );
    }

    const plain = cart.find((l) => l.key === lineKey(item.id, [], null));

    return (
      <Quantity
        addLabel={words.add}
        labels={{ add: `Add ${t(item.name)}`, more: `Add one more ${t(item.name)}`, less: `Remove one ${t(item.name)}` }}
        quantity={plain?.quantity ?? 0}
        onChange={(delta) => changeLine(item.id, [], null, delta)}
      />
    );
  };

  const latestItem = latestPick && items.get(latestPick.menuItemId);

  // The Cart, its status and Send belong with the Menu and the Order; the Bill tab has none of them.
  const ordering = tab !== "bill";

  /**
   * One tap calls; a tap while the call is open only finds it, and the status already says it's on its way. The
   * server refuses a new call for a minute after Staff answered, and says so.
   */
  const call = async (change: (tableKey: string) => Promise<Outcome<void>>) => {
    setCalling(true);
    setCallProblem(null);
    const outcome = await change(tableKey);
    setCalling(false);

    if (outcome.kind === "rejected") {
      // The server's words are English; the one refusal a Guest meets here is said in their language.
      setCallProblem(outcome.status === 409 && change === callWaiter ? words.callTooSoon : outcome.message);
    } else if (outcome.kind === "unreachable") {
      setCallProblem(words.callFailed);
    }

    await reloadOrder();
  };

  const header = (
    <header className="top">
      <div>
        <h1>{t(menu.restaurant)}</h1>
        <p>
          {words.table} {menu.table}
        </p>
      </div>
      {seat === "joined" && (
        <button
          type="button"
          className="bell"
          disabled={calling || waiterCall?.status === "Coming"}
          onClick={() => void call(callWaiter)}
        >
          <span aria-hidden="true">🔔</span> {words.callWaiter}
        </button>
      )}
      <button type="button" className="lang" lang={language === "en" ? "bn" : "en"} onClick={switchLanguage}>
        {words.switchTo}
      </button>
      {seat === "joined" && waiterCall?.status === "Called" && (
        <div className="waiter-call" role="status">
          {fill(words.waiterCalledBy, { guest: waiterCall.by })}
          {waiterCall.mine && (
            <button type="button" className="link" disabled={calling} onClick={() => void call(cancelWaiterCall)}>
              {words.cancelCall}
            </button>
          )}
        </div>
      )}
      {seat === "joined" && waiterCall?.status === "Coming" && (
        <div className="waiter-call coming" role="status">
          {words.waiterComing}
        </div>
      )}
      {callProblem && (
        <div className="waiter-call failed" role="alert">
          {callProblem}
        </div>
      )}
      {seat === "joined" && banner && (
        // News from the Restaurant, such as a delay, stays up until the Guest closes it; Guests can't reply.
        <div className="table-message" role="alert">
          <span>
            {tableMessageText(banner, language)}
            <small>{words.fromRestaurant}</small>
          </span>
          <button type="button" className="link" aria-label={words.closeMessage} onClick={() => setBanner(null)}>
            ✕
          </button>
        </div>
      )}
    </header>
  );

  // The Order closed: the phone keeps its paid Bill, read-only, until the Guest leaves the page.
  if (seat === "paid" && paidBill) {
    return (
      <main lang={language}>
        {header}
        <PaidBillPage bill={paidBill} language={language} words={words} />
      </main>
    );
  }

  return (
    <main lang={language}>
      {header}

      {tab === "order" ? (
        <OrderTab
          table={menu.table}
          others={others}
          rounds={rounds}
          messages={messages}
          elapsedMs={Math.max(0, now - orderReadAt)}
          items={items}
          language={language}
          words={words}
          onMeToo={meToo}
          onMeTooFromRound={(roundId, lineId) => void copyFromRound(meTooFromRound(tableKey, roundId, lineId))}
          onCopyRound={(roundId) => void copyFromRound(copyRound(tableKey, roundId))}
        />
      ) : tab === "bill" ? (
        <BillTab tableKey={tableKey} bill={bill} language={language} words={words} onAsked={() => void reloadOrder()} />
      ) : openItem ? (
        <ItemDetail
          key={openItem.id}
          item={openItem}
          language={language}
          words={words}
          alreadyOrdered={alreadyOrdered(openItem.id)}
          onAdd={(optionIds, note) => {
            changeLine(openItem.id, optionIds, note, 1);
            history.back();
          }}
        />
      ) : (
        <>
          <nav className="chips" aria-label={words.categories}>
            {shown.map(({ category }) => (
              <a key={category.id} href={`#c-${category.id}`}>
                {t(category.name)}
              </a>
            ))}
          </nav>

          <div className="filters" role="group" aria-label={words.filters}>
            {(["vegetarian", "noBeef"] as const).map((filter) => (
              <button
                key={filter}
                type="button"
                aria-pressed={filters[filter]}
                onClick={() => setFilters({ ...filters, [filter]: !filters[filter] })}
              >
                {words[filter]}
              </button>
            ))}
          </div>

          {shown.length === 0 && <p className="nothing">{words.nothingFits}</p>}

          {shown.map(({ category, items }) => (
            <section key={category.id} id={`c-${category.id}`} className="category">
              <h2>{t(category.name)}</h2>

              {items.map((item) => {
                const by = pickedBy(item.id);

                return (
                  <div className={canOrder(item) ? "item" : "item greyed"} key={item.id} data-testid="menu-item">
                    <button type="button" className="open" onClick={() => openDetail(item.id)}>
                      <Thumbnail item={item} name={t(item.name)} colour={category.colour} words={words} />
                      <span className="text">
                        <b>{t(item.name)}</b>
                        {t(item.shortDescription) && <span className="short">{t(item.shortDescription)}</span>}
                        <Labels item={item} language={language} words={words} />
                        {by.length > 0 && <span className="picked-by">👀 {fill(words.pickedThis, { guests: by.join(", ") })}</span>}
                        <span className="meta">
                          {servesLabel(item, language) && <span>{servesLabel(item, language)}</span>}
                          <span className="price">{formatTaka(item.pricePoisha)}</span>
                        </span>
                      </span>
                    </button>
                    {rowControl(item)}
                  </div>
                );
              })}
            </section>
          ))}
        </>
      )}

      <div className="cartbar">
        <div className="inner">
          {bill?.billRequested && (
            <div className="notice staffComing" role="status">
              {words.staffComing}
            </div>
          )}

          {notice && (
            <div className={`notice ${notice.words}`} role="status">
              {fill(words[notice.words], {
                round: digits(notice.round, language),
                n: notice.minutes === null ? "" : digits(notice.minutes, language),
                item: notice.item ? t(notice.item) : "",
              })}
            </div>
          )}

          {copyNote && (
            <div className="notice copied" role="status">
              {copyNote}
            </div>
          )}

          {latestPick && latestItem && tab !== "order" && (
            <button type="button" className="pick-strip" onClick={() => showTab("order")}>
              👀 {fill(words.justPicked, { guest: latestPick.guest, item: t(latestItem.name) })}
              <small>{words.seeTablePicks}</small>
            </button>
          )}

          {ordering && cart.length > 0 && (
            <section className="cart" aria-label={words.cart}>
              {cart.map((line) => {
                const item = items.get(line.menuItemId);
                if (!item) {
                  return null;
                }

                const name = t(item.name);
                const { options } = picked(item, line.optionIds);
                // Lines of one Menu Item differ by their Options and note, so their buttons say which.
                const which = [name, ...options.map((o) => t(o.name)), line.note].filter(Boolean).join(", ");

                return (
                  <div key={line.key} className="line" data-testid="cart-line">
                    <div>
                      <b>{name}</b>
                      {options.length > 0 && <small>{options.map((o) => t(o.name)).join(" · ")}</small>}
                      {line.note && <small className="note">“{line.note}”</small>}
                    </div>
                    <Quantity
                      addLabel={words.add}
                      labels={{ add: `${which}: one more`, more: `${which}: one more`, less: `${which}: one less` }}
                      quantity={line.quantity}
                      max={MAX_QUANTITY_PER_LINE}
                      onChange={(delta) => changeLine(line.menuItemId, line.optionIds, line.note, delta)}
                    />
                  </div>
                );
              })}

              {others.map((other) => (
                <FoldedCart key={other.guestId} cart={other} items={items} language={language} words={words} onMeToo={meToo} />
              ))}
            </section>
          )}

          {ordering && state.kind === "sent" && <div className="status sent">{words.sent}</div>}
          {ordering && state.kind === "unreachable" && <div className="status failed">{words.unreachable}</div>}
          {ordering && state.kind === "rejected" && (
            <div className="status failed" role="alert">
              {words.rejected}
              {state.reason && <small lang="en">{state.reason}</small>}
            </div>
          )}
          {ordering && state.kind === "overLimit" && (
            <div className="status failed" role="alert">
              {limitWords(state.limit, state.seconds, language, words)}
            </div>
          )}

          {seat === "removed" ? (
            <div className="status failed" role="alert">
              {words.removedPhone}
            </div>
          ) : seat === "needsCode" ? (
            <TableCodeEntry tableKey={tableKey} language={language} words={words} onJoined={() => setSeat("joined")} />
          ) : (
            ordering && (
              <button className="send" disabled={count === 0 || state.kind === "sending"} onClick={send}>
                {sendLabel}
              </button>
            )
          )}

          <nav className="tabs" role="tablist" aria-label={words.tabs}>
            {(["menu", "order", "bill"] as const).map((name) => (
              <button
                key={name}
                type="button"
                role="tab"
                aria-selected={tab === name}
                onClick={() => showTab(name)}
              >
                {words[`${name}Tab`]}
                {name === "order" && rounds.length > 0 && ` (${digits(rounds.length, language)})`}
              </button>
            ))}
          </nav>
        </div>
      </div>
    </main>
  );
}

/** Lines of another Guest's Cart, each with "Me too" to copy it, with its Options, into this phone's Cart. */
function GuestCartLines({
  cart,
  items,
  language,
  words,
  onMeToo,
}: {
  cart: GuestCart;
  items: Map<string, MenuItem>;
  language: Language;
  words: Words;
  onMeToo: (line: LineRequest) => void;
}) {
  return cart.lines.map((line, index) => {
    const item = items.get(line.menuItemId);
    if (!item) {
      return null;
    }

    const name = inLanguage(item.name, language);
    const options = picked(item, line.optionIds).options.map((o) => inLanguage(o.name, language));

    return (
      <div key={index} className="line">
        <div>
          <span>
            {digits(line.quantity, language)}× {name}
          </span>
          {options.length > 0 && <small>{options.join(" · ")}</small>}
        </div>
        {canOrder(item) && (
          <button type="button" className="add" aria-label={`Me too: ${name} (${cart.guest})`} onClick={() => onMeToo(line)}>
            {words.meToo}
          </button>
        )}
      </div>
    );
  });
}

/** Another Guest's Cart in the Cart review: one line, which opens on tap. */
function FoldedCart(props: {
  cart: GuestCart;
  items: Map<string, MenuItem>;
  language: Language;
  words: Words;
  onMeToo: (line: LineRequest) => void;
}) {
  const [open, setOpen] = useState(false);
  const { cart, language, words } = props;
  const count = cart.lines.reduce((sum, l) => sum + l.quantity, 0);

  return (
    <div className="folded" data-testid="folded-cart">
      <button type="button" className="fold" aria-expanded={open} onClick={() => setOpen(!open)}>
        <span>
          👀 <b>{cart.guest}</b> · {fill(words.picked, { n: digits(count, language) })}
        </span>
        <span className="muted">{open ? words.hide : words.show}</span>
      </button>
      {open && <GuestCartLines {...props} />}
    </div>
  );
}

/** Taka as the Guest reads it: Bangla digits in Bangla. */
const money = (poisha: number, language: Language) =>
  language === "bn" ? toBanglaDigits(formatTaka(poisha)) : formatTaka(poisha);

/**
 * The paid Bill, read-only, as the phone keeps it after the Order closed: its number, date and time, the Restaurant
 * and its BIN, the buyer, each item with its VAT, the sums and the Payments that settled it.
 */
function PaidBillPage({ bill, language, words }: { bill: PaidBill; language: Language; words: Words }) {
  const percent = (n: number) => digits(n, language);
  const paidAt = new Date(bill.paidAt).toLocaleString(language === "bn" ? "bn-BD" : "en-GB", {
    timeZone: "Asia/Dhaka",
    dateStyle: "medium",
    timeStyle: "short",
  });
  const sums = billSums(bill, language, words);

  return (
    <section className="tab-page paid-bill" aria-label={words.billTab}>
      <p className="paid-thanks" role="status">
        {words.paidThanks}
      </p>
      <h2>{fill(words.billNumber, { n: digits(bill.number, language) })}</h2>
      <p className="muted">
        {inLanguage(bill.restaurant, language)}
        {bill.restaurantBin && <> · {fill(words.restaurantBin, { bin: bill.restaurantBin })}</>}
        <br />
        {paidAt}
        {bill.vatChallanNumber && <> · {fill(words.vatChallan, { n: bill.vatChallanNumber })}</>}
        {bill.buyerName && (
          <>
            <br />
            {fill(words.buyer, { name: bill.buyerName, bin: bill.buyerBin ?? "" })}
          </>
        )}
      </p>

      <div className="bill-lines">
        {bill.lines.map((line, index) => (
          <div key={index} className="row" data-testid="bill-line">
            <span>
              {digits(line.quantity, language)}× {inLanguage(line.name, language)}
              {line.options.length > 0 && <small>{line.options.map((o) => inLanguage(o, language)).join(" · ")}</small>}
              {line.vatPercent > 0 && (
                <small>
                  {fill(words.lineVat, {
                    price: money(line.unitPriceBeforeVatPoisha, language),
                    rate: percent(line.vatPercent),
                    vat: money(line.vatPoisha, language),
                    total: money(line.totalWithVatPoisha, language),
                  })}
                </small>
              )}
            </span>
            <span>{money(line.unitPricePoisha * line.quantity, language)}</span>
          </div>
        ))}
      </div>

      <div className="bill-sums">
        {sums.map((sum) => (
          <div key={sum.label} className={sum.className ? `row ${sum.className}` : "row"} data-testid="bill-sum">
            <span>{sum.label}</span>
            <span>{sum.poisha < 0 ? `−${money(-sum.poisha, language)}` : money(sum.poisha, language)}</span>
          </div>
        ))}
      </div>

      <div className="bill-sums">
        {bill.payments.map((payment, index) => (
          <div key={index} className="row" data-testid="bill-payment">
            <span>{payment.method === "Cash" ? words.paidCash : words.paidCard}</span>
            <span>{money(payment.amountPoisha, language)}</span>
          </div>
        ))}
      </div>

      <p className="muted">{words.orderAgain}</p>
    </section>
  );
}

/**
 * A Bill's sums, top to bottom: subtotal, any Discount (with its reason), service charge, VAT, rounding and the
 * total. A Discount and the rounding are taken off, so they are below 0.
 */
function billSums(bill: Bill | PaidBill, language: Language, words: Words) {
  const percent = (n: number) => digits(n, language);
  const sums: { label: string; poisha: number; className?: string }[] = [
    { label: words.subtotal, poisha: bill.subtotalPoisha },
  ];
  if (bill.discountPoisha > 0) {
    sums.push({ label: words.discount, poisha: -bill.discountPoisha });
  }

  sums.push(
    { label: fill(words.serviceCharge, { n: percent(bill.serviceChargePercent) }), poisha: bill.serviceChargePoisha },
    {
      label: fill(bill.pricesIncludeVat ? words.vatIncluded : words.vat, { n: percent(bill.vatPercent) }),
      poisha: bill.vatPoisha,
    },
    { label: words.rounding, poisha: bill.roundingPoisha },
    { label: words.total, poisha: bill.totalPoisha, className: "total" },
  );

  return sums;
}

/**
 * The Bill tab: every item not Voided, then subtotal, service charge, VAT, rounding and the total, the same on every
 * phone at the Table. Any phone can ask for the Bill; every phone then shows that Staff are coming.
 */
function BillTab({
  tableKey,
  bill,
  language,
  words,
  onAsked,
}: {
  tableKey: string;
  bill: Bill | null;
  language: Language;
  words: Words;
  onAsked: () => void;
}) {
  const [asking, setAsking] = useState(false);
  const [failed, setFailed] = useState(false);

  if (!bill || bill.lines.length === 0) {
    return (
      <section className="tab-page">
        <h2>{words.billTab}</h2>
        <p className="muted">{words.billLater}</p>
      </section>
    );
  }

  const ask = async () => {
    setAsking(true);
    setFailed(false);
    const outcome = await askForTheBill(tableKey);
    setAsking(false);

    if (outcome.kind === "ok") {
      onAsked();
    } else {
      setFailed(true);
    }
  };

  const sums = billSums(bill, language, words);

  return (
    <section className="tab-page" aria-label={words.billTab}>
      <h2>{words.billTab}</h2>
      <p className="muted">{words.billEveryone}</p>

      <div className="bill-lines">
        {bill.lines.map((line, index) => (
          <div key={index} className="row" data-testid="bill-line">
            <span>
              {digits(line.quantity, language)}× {inLanguage(line.name, language)}
              {line.options.length > 0 && <small>{line.options.map((o) => inLanguage(o, language)).join(" · ")}</small>}
            </span>
            <span>{money(line.totalPoisha, language)}</span>
          </div>
        ))}
      </div>

      <div className="bill-sums">
        {sums.map((sum) => (
          <div key={sum.label} className={sum.className ? `row ${sum.className}` : "row"} data-testid="bill-sum">
            <span>{sum.label}</span>
            <span>{sum.poisha < 0 ? `−${money(-sum.poisha, language)}` : money(sum.poisha, language)}</span>
          </div>
        ))}
      </div>

      {bill.billRequested ? (
        <p className="muted">{words.payAtCounter}</p>
      ) : (
        <button type="button" className="send ask-bill" disabled={asking} onClick={() => void ask()}>
          {asking ? words.asking : words.askForBill}
        </button>
      )}
      {failed && (
        <div className="status failed" role="alert">
          {words.askFailed}
        </div>
      )}
    </section>
  );
}

/** A message's time of day, in Bangladesh time, as the Guest reads it. */
const clockTime = (at: string, language: Language) =>
  new Date(at).toLocaleTimeString(language === "bn" ? "bn-BD" : "en-GB", {
    timeZone: "Asia/Dhaka",
    hour: "numeric",
    minute: "2-digit",
  });

/**
 * The Order tab: what the others are picking now, then a timeline of every Round sent to the kitchen (by whom and
 * where it is) and every message from the Restaurant, in the order they came.
 */
function OrderTab({
  table,
  others,
  rounds,
  messages,
  elapsedMs,
  items,
  language,
  words,
  onMeToo,
  onMeTooFromRound,
  onCopyRound,
}: {
  table: string;
  others: GuestCart[];
  rounds: OrderRound[];
  /** The Restaurant's messages to the Table, oldest first. */
  messages: TableMessage[];
  /** How long ago the Rounds were read, so cooking countdowns move on between reads. */
  elapsedMs: number;
  items: Map<string, MenuItem>;
  language: Language;
  words: Words;
  onMeToo: (line: LineRequest) => void;
  /** "+ Me too" on a line of a sent Round. */
  onMeTooFromRound: (roundId: string, lineId: string) => void;
  /** "Copy <Guest>'s picks to my Cart": a whole sent Round. */
  onCopyRound: (roundId: string) => void;
}) {
  return (
    <section className="tab-page">
      <h2>{fill(words.ourOrder, { table })}</h2>
      <p className="muted">{words.everyoneSees}</p>

      {others.length > 0 && (
        <>
          <h3>{words.pickingNow}</h3>
          {others.map((cart) => (
            <div key={cart.guestId} className="card picking" data-testid="picking-now">
              <div className="head">
                <b>{cart.guest}</b>
                <span className="pill">{words.notSentYet}</span>
              </div>
              <GuestCartLines cart={cart} items={items} language={language} words={words} onMeToo={onMeToo} />
            </div>
          ))}
          <h3>{words.sentToKitchen}</h3>
        </>
      )}

      {rounds.length === 0 && <p className="muted">{words.nothingSent}</p>}

      {timeline(rounds, messages).map((entry) =>
        entry.kind === "message" ? (
          <div key={entry.message.id} className="card message" data-testid="table-message">
            <b>{tableMessageText(entry.message, language)}</b>
            <small className="muted">
              {words.fromRestaurant} · {clockTime(entry.message.sentAt, language)}
            </small>
          </div>
        ) : (
          roundCard(entry.round, entry.index)
        ),
      )}
    </section>
  );

  function roundCard(round: OrderRound, index: number) {
    return (
      <div key={round.id} className={`card ${round.status}`} data-testid="order-round">
        <div className="head">
          <b>{fill(words.round, { n: digits(index + 1, language) })}</b>
          <span className={`pill ${round.status}`}>
            {statusWords(round, elapsedMs, language, words)}
          </span>
        </div>
        <small className="muted">
          {round.byStaff ? words.byStaff : round.mine ? words.byYou : fill(words.by, { guest: round.by })}
        </small>
        {round.lines.map((line) => {
          const name = inLanguage(line.name, language);
          const quantityAndName = `${digits(line.quantity, language)}× ${name}`;

          return (
            <div key={line.id} className={line.voided ? "line voided" : "line"} data-testid="round-line">
              <div>
                <span>{line.voided ? <s>{quantityAndName}</s> : quantityAndName}</span>
                {line.voided && <small className="removed">{words.removedByStaff}</small>}
                {line.options.length > 0 && <small>{line.options.map((o) => inLanguage(o, language)).join(" · ")}</small>}
                {line.note && <small className="note">“{line.note}”</small>}
              </div>
              {!line.voided && round.status !== "Voided" && (
                <button
                  type="button"
                  className="add"
                  aria-label={`Me too: ${name} (${fill(words.round, { n: digits(index + 1, language) })})`}
                  onClick={() => onMeTooFromRound(round.id, line.id)}
                >
                  {words.meToo}
                </button>
              )}
            </div>
          );
        })}
        {round.status !== "Voided" && round.lines.some((l) => !l.voided) && (
          <button type="button" className="copy" onClick={() => onCopyRound(round.id)}>
            {round.byStaff ? words.copyStaffPicks : round.mine ? words.copyMyPicks : fill(words.copyPicks, { guest: round.by })}
          </button>
        )}
      </div>
    );
  }
}

/** Rounds, numbered in the order they were sent, and the Restaurant's messages, together in the order they came. */
function timeline(rounds: OrderRound[], messages: TableMessage[]) {
  type Entry =
    | { kind: "round"; at: number; round: OrderRound; index: number }
    | { kind: "message"; at: number; message: TableMessage };

  const entries: Entry[] = [
    ...rounds.map((round, index) => ({ kind: "round" as const, at: Date.parse(round.sentAt), round, index })),
    ...messages.map((message) => ({ kind: "message" as const, at: Date.parse(message.sentAt), message })),
  ];

  return entries.sort((a, b) => a.at - b.at);
}

/**
 * A Menu Item's detail page: everything about it, its Option Groups to answer and a note to add. The price and
 * serves-N follow the picks, and it can't be added until every required group is answered.
 */
function ItemDetail({
  item,
  language,
  words,
  alreadyOrdered,
  onAdd,
}: {
  item: MenuItem;
  language: Language;
  words: Words;
  /** How many of it the Table's Rounds hold already. */
  alreadyOrdered: number;
  onAdd: (optionIds: string[], note: string | null) => void;
}) {
  const [picks, setPicks] = useState<string[]>([]);
  const [note, setNote] = useState("");
  const t = (text: Bilingual) => inLanguage(text, language);

  const withPicks = picked(item, picks);
  const serves = servesLabel(withPicks.serves, language);
  const whyNot = whyNotOrderable(item, language, words);

  /** Picks within one group: one replaces the other in a pick-one group; several add up to the maximum. */
  const pick = (group: OptionGroup, optionId: string | null, on: boolean) => {
    const others = picks.filter((id) => !group.options.some((o) => o.id === id));
    const inGroup = picks.filter((id) => group.options.some((o) => o.id === id));

    if (!group.pickSeveral) {
      setPicks(optionId ? [...others, optionId] : others);
    } else if (optionId) {
      setPicks(on ? [...picks, optionId] : [...others, ...inGroup.filter((id) => id !== optionId)]);
    }
  };

  return (
    <article className="detail">
      <button type="button" className="back" onClick={() => history.back()}>
        {words.back}
      </button>
      <Gallery item={item} name={t(item.name)} language={language} words={words} />
      <h2>{t(item.name)}</h2>
      <Labels item={item} language={language} words={words} />
      {whyNot && <p className="why-not">{whyNot}</p>}
      <p className="price">
        <b>{formatTaka(withPicks.unitPricePoisha)}</b>
        {serves && <span className="serves">{serves}</span>}
      </p>
      {alreadyOrdered > 0 && <p className="already">{fill(words.alreadyOrdered, { n: digits(alreadyOrdered, language) })}</p>}
      {t(item.shortDescription) && <p className="short">{t(item.shortDescription)}</p>}
      {t(item.longDescription) && <p className="long">{t(item.longDescription)}</p>}
      {t(item.ingredients) && (
        <section>
          <h3>{words.ingredients}</h3>
          <p>{t(item.ingredients)}</p>
        </section>
      )}

      {item.optionGroups.map((group) => {
        const picked = group.options.filter((o) => picks.includes(o.id)).length;
        const full = picked >= mostPicks(group);

        return (
          <fieldset key={group.id} className="group">
            <legend>
              {t(group.name)}
              <small>
                {group.required ? words.required : ""}
                {group.pickSeveral && group.maxPicks !== null && ` ${words.pickUpTo} ${group.maxPicks}`}
              </small>
            </legend>

            {!group.pickSeveral && !group.required && (
              <label className="pick">
                <input type="radio" name={group.id} checked={picked === 0} onChange={() => pick(group, null, true)} />
                <span>{words.none}</span>
              </label>
            )}

            {group.options.map((option) => {
              const on = picks.includes(option.id);

              return (
                <label key={option.id} className="pick">
                  <input
                    type={group.pickSeveral ? "checkbox" : "radio"}
                    name={group.id}
                    checked={on}
                    disabled={group.pickSeveral && !on && full}
                    onChange={(e) => pick(group, option.id, e.target.checked)}
                  />
                  <span>{t(option.name)}</span>
                  {option.priceAdditionPoisha > 0 && <span className="extra">+ {formatTaka(option.priceAdditionPoisha)}</span>}
                </label>
              );
            })}
          </fieldset>
        );
      })}

      <label className="note-field">
        {words.note}
        <textarea
          rows={2}
          maxLength={MAX_NOTE_LENGTH}
          placeholder={words.notePlaceholder}
          value={note}
          onChange={(e) => setNote(e.target.value)}
        />
      </label>

      <button
        type="button"
        className="send"
        disabled={!withPicks.complete || whyNot !== null}
        onClick={() => onAdd(withPicks.options.map((o) => o.id), note.trim() || null)}
      >
        {words.addToCart} · {formatTaka(withPicks.unitPricePoisha)}
      </button>
    </article>
  );
}

/**
 * Where a phone that hasn't joined the Table enters the Table Code Staff tell the Guests seated there, with the
 * name the others will see on its picks. A wrong code says how many tries are left; after 5, the phone waits 5
 * minutes.
 */
function TableCodeEntry({
  tableKey,
  language,
  words,
  onJoined,
}: {
  tableKey: string;
  language: Language;
  words: Words;
  onJoined: () => void;
}) {
  const [name, setName] = useState("");
  const [code, setCode] = useState("");
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);

  const join = async (e: FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setProblem(null);

    const outcome = await joinTable(tableKey, code, name.trim());
    setBusy(false);

    if (outcome.kind === "ok") {
      onJoined();
      return;
    }

    setCode("");
    const limit = outcome.kind === "rejected" ? guestLimit(outcome.limit) : null;
    if (outcome.kind === "rejected" && outcome.status === 423) {
      setProblem(words.lockedOut);
    } else if (outcome.kind === "rejected" && limit) {
      setProblem(limitWords(limit, outcome.retryAfterSeconds, language, words));
    } else if (outcome.kind === "rejected" && outcome.triesLeft !== null) {
      setProblem(
        outcome.triesLeft === 1 ? words.wrongCodeOneLeft : words.wrongCode.replace("{n}", digits(outcome.triesLeft, language)),
      );
    } else if (outcome.kind === "unreachable") {
      setProblem(words.unreachable);
    } else {
      setProblem("message" in outcome ? outcome.message : words.unreachable);
    }
  };

  return (
    <form className="table-code" onSubmit={join}>
      <b>{words.tableCode}</b>
      <small>{words.askStaff}</small>
      <input
        className="name"
        aria-label={words.nameLabel}
        placeholder={words.namePlaceholder}
        autoComplete="given-name"
        maxLength={MAX_NAME_LENGTH}
        required
        value={name}
        onChange={(e) => setName(e.target.value)}
      />
      <div className="row">
        <input
          aria-label={words.codeLabel}
          inputMode="numeric"
          autoComplete="off"
          pattern={`[0-9]{${TABLE_CODE_LENGTH}}`}
          maxLength={TABLE_CODE_LENGTH}
          required
          value={code}
          onChange={(e) => setCode(e.target.value.replace(/\D/g, ""))}
        />
        <button className="send" type="submit" disabled={busy || code.length !== TABLE_CODE_LENGTH || !name.trim()}>
          {busy ? words.joining : words.join}
        </button>
      </div>
      {problem && (
        <p className="status failed" role="alert">
          {problem}
        </p>
      )}
    </form>
  );
}

function Quantity({
  addLabel,
  labels,
  quantity,
  max,
  onChange,
}: {
  addLabel: string;
  /** What a screen reader says for each button; tests find them by these. */
  labels: { add: string; more: string; less: string };
  quantity: number;
  /** The most it goes up to, if there is a most. */
  max?: number;
  onChange: (delta: number) => void;
}) {
  return quantity ? (
    <span className="qty">
      <button aria-label={labels.less} onClick={() => onChange(-1)}>
        −
      </button>
      {quantity}
      <button aria-label={labels.more} disabled={max !== undefined && quantity >= max} onClick={() => onChange(1)}>
        +
      </button>
    </span>
  ) : (
    <button className="add" aria-label={labels.add} onClick={() => onChange(1)}>
      {addLabel}
    </button>
  );
}
