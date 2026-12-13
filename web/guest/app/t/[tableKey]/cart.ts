import { useCallback, useEffect, useRef, useState } from "react";
import {
  changeQuantity,
  guestLimit,
  lineKey,
  lineRequest,
  linesTotal,
  publishCart,
  putLine,
  sendableLines,
  sendRound,
  type ChosenLine,
  type GuestLimit,
  type LineRequest,
  type MenuItem,
} from "@khaidai/api-client";

/**
 * A Cart line: a Menu Item with its picked Options and note. The same picks and note add up on one line. A line from
 * a chosen Plan says who picked it, and stays apart from the same dish anyone else picked.
 */
export type CartLine = {
  menuItemId: string;
  optionIds: string[];
  note: string | null;
  quantity: number;
  pickedBy?: string | null;
};

/** What a Cart line is a line of; `pickedBy` only for a line a chosen Plan brought in. */
export type CartPicks = Omit<CartLine, "quantity">;

// rejected: the API refused the Round (its reason, in English, may be shown); overLimit: it hit one of Khaidai's spam
// limits, which the Guest is told in their own language; unreachable: it may not have arrived.
export type SendState =
  | { kind: "idle" }
  | { kind: "sending" }
  | { kind: "sent" }
  | { kind: "rejected"; reason: string | null }
  | { kind: "overLimit"; limit: GuestLimit; seconds: number | null }
  | { kind: "unreachable" };

/** The phone's Cart at one Table, kept on the phone so it survives a refresh or a dropped connection. */
const cartKey = (tableKey: string) => `kd_cart:${tableKey}`;

/** How long the phone waits for picking to settle before it publishes its Cart to the Table. */
const PUBLISH_DELAY_MS = 300;

/** The Cart this phone kept for the Table, or an empty one. */
function keptCart(tableKey: string): CartLine[] {
  try {
    const kept = JSON.parse(localStorage.getItem(cartKey(tableKey)) ?? "[]") as CartLine[];

    return Array.isArray(kept) ? kept : [];
  } catch {
    return [];
  }
}

/** The Cart kept for one Table goes with its Order to the Table Staff moved it to. */
export function moveKeptCart(fromTableKey: string, toTableKey: string) {
  const kept = localStorage.getItem(cartKey(fromTableKey));
  if (kept) {
    localStorage.setItem(cartKey(toTableKey), kept);
    localStorage.removeItem(cartKey(fromTableKey));
  }
}

type CartProps = {
  tableKey: string;
  /** The Menu's Items as the phone read it last, by id: what can be ordered now, and at what price. */
  items: ReadonlyMap<string, MenuItem>;
  /** Whether the phone has joined the Table, so the rest of the Table sees its Cart. */
  publishing: boolean;
  /** The Round arrived. */
  onSent: () => void;
  /** The phone hasn't joined this visit (or the visit moved on). */
  onForbidden: () => Promise<void>;
};

/**
 * The phone's Cart at a Table: kept on the phone, published to the Table once picking settles, and sent to the
 * Kitchen as a Round. Lines that can't be ordered now (Sold Out, or outside their Serving Hours) stay as disabled
 * lines: never sent, not published and not in the total, until the Guest removes them or they can be ordered.
 */
export function useCart({ tableKey, items, publishing, onSent, onForbidden }: CartProps) {
  const [lines, setLines] = useState<CartLine[]>([]);
  const [kept, setKept] = useState(false);
  const [state, setState] = useState<SendState>({ kind: "idle" });
  // The id of a Round that hasn't been confirmed yet; reused on Retry so the kitchen gets it once.
  const [pendingRoundId, setPendingRoundId] = useState<string | null>(null);

  // The Cart lives on the phone: back after a refresh, and kept as it changes.
  useEffect(() => {
    setLines(keptCart(tableKey));
    setKept(true);
  }, [tableKey]);

  useEffect(() => {
    if (kept) {
      localStorage.setItem(cartKey(tableKey), JSON.stringify(lines));
    }
  }, [lines, kept, tableKey]);

  const sendable = sendableLines(lines, items);
  const { count, poisha: totalPoisha } = linesTotal(sendable, items);
  // Disabled lines the Guest sees: a dish the Menu shows but that can't be ordered now.
  const holdsDisabled = lines.some((l) => items.has(l.menuItemId) && !sendable.includes(l));

  // The rest of the Table sees the Cart as it changes, but not its disabled lines, which aren't going to the kitchen;
  // only this phone publishes it, once picking settles. While a Round is sending, the Cart is on its way to the
  // kitchen, and the Round takes its place for the Table.
  const sending = state.kind === "sending";
  const latestSendable = useRef(sendable);
  latestSendable.current = sendable;
  const republish = useCallback(() => void publishCart(tableKey, latestSendable.current.map(lineRequest)), [tableKey]);

  useEffect(() => {
    if (!kept || !publishing || sending) {
      return;
    }

    const publish = setTimeout(republish, PUBLISH_DELAY_MS);

    return () => clearTimeout(publish);
  }, [lines, items, kept, publishing, sending, republish]);

  // A changed Cart is a new Round: what was said about the last one goes.
  const edit = (change: (current: CartLine[]) => CartLine[]) => {
    setState({ kind: "idle" });
    setPendingRoundId(null);
    setLines(change);
  };

  /** Adds `delta` to the line with these picks, starting it if it isn't in the Cart yet; a line stops at the most a Guest may send of it. */
  const change = (picks: CartPicks, delta: number) => edit((current) => changeQuantity(current, picks, delta));

  /** Lines copied from a sent Round: each adds to the line with its picks and note. */
  const add = (copied: LineRequest[]) =>
    edit((current) =>
      copied.reduce(
        (next, l) => changeQuantity(next, { menuItemId: l.menuItemId, optionIds: l.optionIds, note: l.note }, l.quantity),
        current,
      ),
    );

  /**
   * A chosen Plan's picks, each marked with who picked it; those that can't be ordered now come in as disabled lines.
   * Each pick takes its line's quantity, not adds to it: choosing the Plan again never doubles it.
   */
  const choosePlan = (chosen: ChosenLine[]) =>
    edit((current) =>
      chosen.reduce(
        (next, l) =>
          putLine(next, { menuItemId: l.menuItemId, optionIds: l.optionIds, note: null, quantity: l.quantity, pickedBy: l.pickedBy }),
        current,
      ),
    );

  /** The Order closed: nothing is left to send. */
  const clear = useCallback(() => setLines([]), []);

  // Disabled lines are never sent: they stay in the Cart, until the Guest removes them or they can be ordered.
  const send = async () => {
    const roundId = pendingRoundId ?? crypto.randomUUID();
    setPendingRoundId(roundId);
    setState({ kind: "sending" });

    const sent = sendable.map(lineKey);
    const outcome = await sendRound(tableKey, roundId, sendable.map(lineRequest));

    switch (outcome.kind) {
      case "ok":
        setLines((current) => current.filter((l) => !sent.includes(lineKey(l))));
        setPendingRoundId(null);
        setState({ kind: "sent" });
        onSent();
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
        await onForbidden();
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

  return { lines, count, totalPoisha, holdsDisabled, state, change, add, choosePlan, clear, send, republish };
}
