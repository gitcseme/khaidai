// Lines of picks, as a Guest's Cart, a Plan and a Round Staff send for Guests all hold them: what makes two picks
// one line, how a line's quantity changes, and what of it can be sent and what that comes to. Pure, so every app
// keeps its lines in its own state.
import { canOrder, MAX_QUANTITY_PER_LINE, picked, type LineRequest, type MenuItem } from "./index";

/**
 * What a line is a line of: a Menu Item and its picked Options, in any order. A Guest's Cart line also has a note,
 * and one a chosen Plan brought in says who picked it: the same dish with another note, or picked by someone else,
 * is a line of its own. Lines without them (a Plan's picks, a Round for Guests) leave them out.
 */
export type LinePicks = {
  menuItemId: string;
  optionIds: readonly string[];
  note?: string | null;
  pickedBy?: string | null;
};

export type PickedLine = LinePicks & { quantity: number };

/** One key per line: picks that give the same key add up on one line. */
export const lineKey = ({ menuItemId, optionIds, note, pickedBy }: LinePicks) =>
  JSON.stringify([menuItemId, [...optionIds].sort(), note ?? "", ...(pickedBy == null ? [] : [pickedBy])]);

/**
 * The lines with `delta` more (or fewer) of these picks: added to their line, or starting one, which keeps `picks`
 * as given. A line stops at the most a Guest may send of it, however it is added to, and a line at 0 goes.
 */
export function changeQuantity<L extends PickedLine>(lines: readonly L[], picks: Omit<L, "quantity">, delta: number): L[] {
  const key = lineKey(picks);
  const line = lines.find((l) => lineKey(l) === key);
  const quantity = Math.min((line?.quantity ?? 0) + delta, MAX_QUANTITY_PER_LINE);
  const next = line
    ? lines.map((l) => (l === line ? { ...l, quantity } : l))
    : [...lines, { ...picks, quantity } as L];

  return next.filter((l) => l.quantity > 0);
}

/** The lines with `line` in place of the one with its picks, or added: its quantity replaces, never adds up. */
export function putLine<L extends PickedLine>(lines: readonly L[], line: L): L[] {
  const key = lineKey(line);

  return lines.some((l) => lineKey(l) === key) ? lines.map((l) => (lineKey(l) === key ? line : l)) : [...lines, line];
}

/** The line with these picks, if there is one. */
export const findLine = <L extends PickedLine>(lines: readonly L[], picks: LinePicks): L | undefined => {
  const key = lineKey(picks);

  return lines.find((l) => lineKey(l) === key);
};

/**
 * The lines that can be sent: their Menu Item is on the Menu and can be ordered now. A Sold Out dish, or one outside
 * its Serving Hours, stays as a disabled line: never sent and not in the total, until it can be ordered again.
 */
export const sendableLines = <L extends PickedLine>(lines: readonly L[], items: ReadonlyMap<string, MenuItem>): L[] =>
  lines.filter((l) => {
    const item = items.get(l.menuItemId);

    return item !== undefined && canOrder(item);
  });

/** A line's price: one with its Options, times its quantity; 0 for a Menu Item no longer on the Menu. */
export const linePoisha = (line: PickedLine, items: ReadonlyMap<string, MenuItem>) => {
  const item = items.get(line.menuItemId);

  return item ? picked(item, line.optionIds).unitPricePoisha * line.quantity : 0;
};

/** How many dishes the lines hold, and what they come to. */
export const linesTotal = (lines: readonly PickedLine[], items: ReadonlyMap<string, MenuItem>) => ({
  count: lines.reduce((sum, l) => sum + l.quantity, 0),
  poisha: lines.reduce((sum, l) => sum + linePoisha(l, items), 0),
});

/** A line as a Round sends it; who picked it stays on the phone. */
export const lineRequest = ({ menuItemId, quantity, optionIds, note }: PickedLine): LineRequest => ({
  menuItemId,
  quantity,
  optionIds: [...optionIds],
  note: note ?? null,
});
