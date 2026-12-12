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
  getOpenedPlans,
  getTableMenu,
  getTableOrder,
  getTableMessages,
  getWaiterCall,
  guestLimit,
  inLanguage,
  joinTable,
  LIVE_HUB_PATH,
  MAX_NAME_LENGTH,
  MAX_LINES_PER_ROUND,
  MAX_PHONES_PER_ORDER,
  MAX_QUANTITY_PER_LINE,
  mirrorDeviceToken,
  publishCart,
  ROUND_WAIT_SECONDS,
  sendRound,
  TABLE_CODE_LENGTH,
  tableMessageText,
  type Bilingual,
  type Bill,
  type ChosenPlan,
  type CopiedPicks,
  type GuestCart,
  type GuestLimit,
  type Language,
  type LineRequest,
  type MenuItem,
  type OpenedPlan,
  type OrderRound,
  type Outcome,
  type Joined,
  type PaidBill,
  type TableMenu,
  type TableMessage,
  type TableOrder,
  type WaiterCall,
} from "@khaidai/api-client";
import { billSums, ItemDetail, MenuSections, money, Quantity, whyNotOrderable, type Filters } from "../../menu/MenuParts";
import { digits, fill, LANGUAGE_KEY, WORDS, type Words } from "../../menu/words";
import { anythingChanged, ChoosePlanSheet, WhatChangedSheet } from "./ChoosePlan";

/**
 * A Cart line: a Menu Item with its picked Options and note. The same picks and note add up on one line. A line from
 * a chosen Plan says who picked it, and stays apart from the same dish anyone else picked.
 */
type CartLine = {
  key: string;
  menuItemId: string;
  optionIds: string[];
  note: string | null;
  quantity: number;
  pickedBy?: string | null;
};

/** How often the phone reads the Menu again while its Cart holds disabled lines, to see them come back. */
const MENU_RECHECK_MS = 10_000;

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

const lineKey = (menuItemId: string, optionIds: string[], note: string | null, pickedBy: string | null = null) =>
  JSON.stringify([menuItemId, [...optionIds].sort(), note ?? "", ...(pickedBy === null ? [] : [pickedBy])]);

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

export function TableOrdering({ tableKey, menu: firstMenu }: TableOrderingProps) {
  // The Menu as the server rendered it, read again while the Cart holds lines that can't be ordered now.
  const [menu, setMenu] = useState(firstMenu);
  const [language, setLanguage] = useState<Language>(menu.defaultLanguage);
  // "Choose Plan" open, with the Plans this phone opened if read already; and what changed in the Plan just chosen.
  const [choosing, setChoosing] = useState<{ opened: OpenedPlan[] | null } | null>(null);
  const [changed, setChanged] = useState<ChosenPlan | null>(null);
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

  /**
   * Whether a Cart line can be ordered now. A line a chosen Plan brought in for a dish Sold Out or outside its
   * Serving Hours is a disabled line: never sent and not in the total, until the dish can be ordered again.
   */
  const orderable = (line: CartLine) => {
    const item = items.get(line.menuItemId);

    return item !== undefined && canOrder(item);
  };

  const sendable = cart.filter(orderable);

  // The rest of the Table sees the Cart as it changes, but not its disabled lines, which aren't going to the kitchen;
  // only this phone publishes it, once picking settles. While a Round is sending, the Cart is on its way to the
  // kitchen, and the Round takes its place for the Table.
  const sending = state.kind === "sending";
  const latestCart = useRef(sendable);
  latestCart.current = sendable;
  const republish = useCallback(() => void publishCart(tableKey, latestCart.current.map(toRequest)), [tableKey]);

  useEffect(() => {
    if (!cartKept || seat !== "joined" || sending) {
      return;
    }

    const publish = setTimeout(republish, PUBLISH_DELAY_MS);

    return () => clearTimeout(publish);
  }, [cart, menu, cartKept, seat, sending, republish]);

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

  const count = sendable.reduce((sum, l) => sum + l.quantity, 0);
  const total = sendable.reduce((sum, l) => sum + unitPrice(l) * l.quantity, 0);
  // Disabled lines the Guest sees: a dish the Menu shows but that can't be ordered now.
  const holdsDisabled = cart.some((l) => items.has(l.menuItemId) && !orderable(l));

  // While disabled lines wait in the Cart, the phone reads the Menu again now and then: a dish back on sale, or whose
  // Serving Hours began, comes back before the Guest sends. Not a hint, as live updates are elsewhere: Serving Hours
  // begin with no event to push, and Sold Out hints go to the Kitchen only.
  useEffect(() => {
    if (!holdsDisabled) {
      return;
    }

    const recheck = setInterval(async () => {
      const read = await getTableMenu(tableKey);
      if (read.kind === "ok") {
        setMenu(read.value);
      }
    }, MENU_RECHECK_MS);

    return () => clearInterval(recheck);
  }, [holdsDisabled, tableKey]);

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

  /**
   * Adds `delta` to the line with these picks and note, starting it if it isn't in the Cart yet; `pickedBy` for a
   * line a chosen Plan brought in.
   */
  const changeLine = (
    menuItemId: string,
    optionIds: string[],
    note: string | null,
    delta: number,
    pickedBy: string | null = null,
  ) => {
    setState({ kind: "idle" });
    setPendingRoundId(null);

    const key = lineKey(menuItemId, optionIds, note, pickedBy);
    setCart((current) => {
      const line = current.find((l) => l.key === key);
      // A line stops at the most a Guest may send of it, however it is added to.
      const quantity = Math.min((line?.quantity ?? 0) + delta, MAX_QUANTITY_PER_LINE);
      const next = line
        ? current.map((l) => (l.key === key ? { ...l, quantity } : l))
        : [...current, { key, menuItemId, optionIds, note, quantity, pickedBy }];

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

  /**
   * A chosen Plan: everyone's picks into this phone's Cart, each marked with who picked it, those that can't be
   * ordered now as disabled lines; then what changed since the Plan was made, if anything did.
   */
  const choosePlan = (chosen: ChosenPlan) => {
    setChoosing(null);
    setState({ kind: "idle" });
    setPendingRoundId(null);
    // Each pick takes its line's quantity, not adds to it: choosing the Plan again never doubles it.
    setCart((current) =>
      chosen.lines.reduce((next, l) => {
        const key = lineKey(l.menuItemId, l.optionIds, null, l.pickedBy);
        const line = { key, menuItemId: l.menuItemId, optionIds: l.optionIds, note: null, quantity: l.quantity, pickedBy: l.pickedBy };

        return next.some((c) => c.key === key) ? next.map((c) => (c.key === key ? line : c)) : [...next, line];
      }, current),
    );
    if (anythingChanged(chosen)) {
      setChanged(chosen);
    } else {
      setCopyNote(words.nothingChanged);
    }
    showTab("menu");
  };

  /** Right after the Table Code, "Choose Plan" pops up when this phone opened a Plan for the Restaurant. */
  const joined = async () => {
    setSeat("joined");
    const opened = await getOpenedPlans(tableKey);
    if (opened.kind === "ok" && opened.value.length > 0) {
      setChoosing({ opened: opened.value });
    }
  };

  // Disabled lines are never sent: they stay in the Cart, until the Guest removes them or they can be ordered.
  const send = async () => {
    const roundId = pendingRoundId ?? crypto.randomUUID();
    setPendingRoundId(roundId);
    setState({ kind: "sending" });

    const sent = sendable.map((l) => l.key);
    const outcome = await sendRound(tableKey, roundId, sendable.map(toRequest));

    switch (outcome.kind) {
      case "ok":
        setCart((current) => current.filter((l) => !sent.includes(l.key)));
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
          {seat === "joined" && (
            <button type="button" className="choose-plan" onClick={() => setChoosing({ opened: null })}>
              {words.choosePlan}
            </button>
          )}
          <MenuSections
            categories={menu.categories}
            language={language}
            words={words}
            filters={filters}
            onFilters={setFilters}
            onOpen={openDetail}
            pickedBy={pickedBy}
            control={rowControl}
          />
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
                // Lines of one Menu Item differ by their Options, note and who picked them, so their buttons say which.
                const which = [name, ...options.map((o) => t(o.name)), line.note, line.pickedBy].filter(Boolean).join(", ");
                const whyNot = whyNotOrderable(item, language, words);

                return (
                  <div key={line.key} className={whyNot ? "line disabled" : "line"} data-testid="cart-line">
                    <div>
                      <b>
                        {line.quantity > 1 && whyNot && `${digits(line.quantity, language)}× `}
                        {name}
                      </b>
                      {options.length > 0 && <small>{options.map((o) => t(o.name)).join(" · ")}</small>}
                      {line.note && <small className="note">“{line.note}”</small>}
                      {line.pickedBy && <small className="picked-by">{fill(words.pickedBy, { name: line.pickedBy })}</small>}
                      {whyNot && <small className="why-not">{whyNot}</small>}
                    </div>
                    {whyNot ? (
                      <button
                        type="button"
                        className="link"
                        aria-label={`Remove ${which}`}
                        onClick={() => changeLine(line.menuItemId, line.optionIds, line.note, -line.quantity, line.pickedBy ?? null)}
                      >
                        {words.removeLine}
                      </button>
                    ) : (
                      <Quantity
                        addLabel={words.add}
                        labels={{ add: `${which}: one more`, more: `${which}: one more`, less: `${which}: one less` }}
                        quantity={line.quantity}
                        max={MAX_QUANTITY_PER_LINE}
                        onChange={(delta) => changeLine(line.menuItemId, line.optionIds, line.note, delta, line.pickedBy ?? null)}
                      />
                    )}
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
            <TableCodeEntry tableKey={tableKey} language={language} words={words} onJoined={() => void joined()} />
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

      {seat === "joined" && choosing && (
        <ChoosePlanSheet
          tableKey={tableKey}
          opened={choosing.opened}
          language={language}
          words={words}
          onChosen={choosePlan}
          onClose={() => setChoosing(null)}
        />
      )}

      {changed && (
        <WhatChangedSheet
          chosen={changed}
          language={language}
          words={words}
          why={(u) =>
            whyNotOrderable({ soldOut: u.reason === "SoldOut", availableFrom: u.availableFrom }, language, words) ?? ""
          }
          onClose={() => setChanged(null)}
        />
      )}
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
