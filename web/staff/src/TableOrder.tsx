import { useCallback, useEffect, useState } from "react";
import { HubConnectionBuilder, HubConnectionState } from "@microsoft/signalr";
import {
  canOrder,
  formatTaka,
  getStaffTableOrder,
  getTableMenu,
  inLanguage,
  LIVE_HUB_PATH,
  mostPicks,
  picked,
  sendRoundForGuests,
  type LineRequest,
  type MenuItem,
  type StaffMe,
  type StaffTableOrder,
  type TableMenu,
} from "@khaidai/api-client";
import { Problem, useSubmit } from "./forms";
import { Loaded, useScreenData } from "./outcomes";
import { pathOf } from "./routes";
import { SettleBill } from "./Payments";
import { TableActions } from "./TableActions";
import { sentBy, SentLines } from "./Voids";

const STATUS_WORDS = { WaitingForKitchen: "Waiting for kitchen", Cooking: "Cooking", Ready: "Ready", Voided: "Voided" };

/**
 * A Table's Order at /tables/:id, for Waiters, Cashiers, Managers and Owners: every Round of its open Order, by whom,
 * and where it is; a Round sent from here for Guests without a phone or data, which the phones show "by Staff";
 * and, for those whose Roles allow it, Void on each item and the Payments that settle the Bill. The server checks
 * each again.
 */
export function TableOrderScreen({ tableId, me }: { tableId: string; me: StaffMe }) {
  const load = useCallback(() => getStaffTableOrder(tableId), [tableId]);
  const { state, reload } = useScreenData(load);
  const canVoid = me.permissions.includes("VoidItems");
  const takesPayments = me.permissions.includes("PaymentsAndPhones");

  // Live updates: the hub only says the Restaurant's Rounds changed; the page reloads, also on every (re)connect.
  useEffect(() => {
    let disposed = false;
    const hub = new HubConnectionBuilder().withUrl(LIVE_HUB_PATH).withAutomaticReconnect().build();
    const watch = async () => {
      await hub.invoke("WatchTableOrders");
      if (!disposed) {
        void reload();
      }
    };

    hub.on("changed", () => !disposed && void reload());
    hub.onreconnected(() => void watch().catch(() => {}));
    hub.start().then(watch).catch(() => {});

    return () => {
      disposed = true;
      if (hub.state !== HubConnectionState.Disconnected) {
        void hub.stop();
      }
    };
  }, [reload]);

  return (
    <Loaded state={state} loading="Loading the Order…" notFound="This Table isn't here any more.">
      {(order) => (
        <main className="table-order">
          <p>
            <a href={pathOf({ name: "tables" })}>← Tables</a>
          </p>
          <h1>Table {order.table}</h1>

          {order.rounds.length === 0 ? (
            <p className="empty">Nothing sent yet.</p>
          ) : (
            <ul className="rounds">
              {order.rounds.map((round, index) => (
                <li key={round.id} className={`round ${round.status}`} data-testid="table-round">
                  <div className="head">
                    <b>Round {index + 1}</b>
                    <span className={`state ${round.status}`}>{STATUS_WORDS[round.status]}</span>
                  </div>
                  <div className="meta">
                    <small>{sentBy(round)}</small>
                  </div>
                  <SentLines roundId={round.id} lines={round.lines} canVoid={canVoid && round.status !== "Voided"} reload={reload} />
                </li>
              ))}
            </ul>
          )}

          {takesPayments && <SettleBill order={order} />}

          <TableActions order={order} me={me} reload={reload} />

          <RoundForGuests order={order} onSent={reload} />
        </main>
      )}
    </Loaded>
  );
}

/** A line being picked for the Guests: a Menu Item with its Options, and how many. */
type DraftLine = LineRequest & { key: string };

/** Picking a Round for Guests without a phone, from the Menu as the Table's Guests see it. */
function RoundForGuests({ order, onSent }: { order: StaffTableOrder; onSent: () => Promise<void> }) {
  const load = useCallback(() => getTableMenu(order.key), [order.key]);
  const { state } = useScreenData(load);
  const [lines, setLines] = useState<DraftLine[]>([]);
  const [asking, setAsking] = useState<string | null>(null);
  const [sent, setSent] = useState(false);
  // Kept while a send didn't answer, so trying again never sends the Round twice.
  const [roundId, setRoundId] = useState(() => crypto.randomUUID());
  const { error, busy, run } = useSubmit();

  const change = (menuItemId: string, optionIds: string[], delta: number) => {
    setSent(false);
    const key = JSON.stringify([menuItemId, [...optionIds].sort()]);
    setLines((current) => {
      const line = current.find((l) => l.key === key);
      const next = line
        ? current.map((l) => (l.key === key ? { ...l, quantity: l.quantity + delta } : l))
        : [...current, { key, menuItemId, optionIds, note: null, quantity: delta }];

      return next.filter((l) => l.quantity > 0);
    });
  };

  const send = () =>
    void run(
      () => sendRoundForGuests(order.tableId, roundId, lines.map(({ menuItemId, quantity, optionIds, note }) => ({ menuItemId, quantity, optionIds, note }))),
      async () => {
        setLines([]);
        setRoundId(crypto.randomUUID());
        setSent(true);
        await onSent();
      },
    );

  return (
    <section className="panel round-for-guests">
      <h2>Send a Round for Guests</h2>
      <p className="hint">For Guests without a phone or data. Their Table sees it "by Staff".</p>
      <Loaded state={state} loading="Loading the Menu…">
        {(menu: TableMenu) => {
          const items = new Map(menu.categories.flatMap((c) => c.items).map((i) => [i.id, i]));
          const count = lines.reduce((sum, l) => sum + l.quantity, 0);
          const total = lines.reduce((sum, l) => {
            const item = items.get(l.menuItemId);

            return sum + (item ? picked(item, l.optionIds).unitPricePoisha * l.quantity : 0);
          }, 0);

          return (
            <>
              {menu.categories.map((category) => (
                <div key={category.id} className="menu-category">
                  <h3>{inLanguage(category.name, "en")}</h3>
                  {category.items.map((item) => {
                    const name = inLanguage(item.name, "en");

                    return (
                      <div key={item.id} className="menu-row" data-testid="menu-row">
                        <span>
                          {name} · {formatTaka(item.pricePoisha)}
                          {!canOrder(item) && <em> · {item.soldOut ? "Sold out" : `from ${item.availableFrom}`}</em>}
                        </span>
                        {canOrder(item) && asking !== item.id && (
                          <button
                            type="button"
                            aria-label={`Add ${name}`}
                            onClick={() => (item.optionGroups.length > 0 ? setAsking(item.id) : change(item.id, [], 1))}
                          >
                            + Add
                          </button>
                        )}
                        {asking === item.id && (
                          <OptionsPicker
                            item={item}
                            onAdd={(optionIds) => {
                              change(item.id, optionIds, 1);
                              setAsking(null);
                            }}
                            onCancel={() => setAsking(null)}
                          />
                        )}
                      </div>
                    );
                  })}
                </div>
              ))}

              {lines.length > 0 && (
                <div className="draft" aria-label="This Round">
                  {lines.map((line) => {
                    const item = items.get(line.menuItemId);
                    if (!item) {
                      return null;
                    }

                    const name = inLanguage(item.name, "en");
                    const options = picked(item, line.optionIds).options.map((o) => inLanguage(o.name, "en"));
                    const which = [name, ...options].join(", ");

                    return (
                      <div key={line.key} className="line" data-testid="draft-line">
                        <span>
                          {line.quantity}× {name}
                          {options.length > 0 && <small> · {options.join(" · ")}</small>}
                        </span>
                        <span className="qty">
                          <button type="button" aria-label={`${which}: one less`} onClick={() => change(line.menuItemId, line.optionIds, -1)}>
                            −
                          </button>
                          <button type="button" aria-label={`${which}: one more`} onClick={() => change(line.menuItemId, line.optionIds, 1)}>
                            +
                          </button>
                        </span>
                      </div>
                    );
                  })}
                </div>
              )}

              <Problem error={error} />
              {sent && <p className="hint">Round sent to the kitchen.</p>}
              <button type="button" className="send" disabled={busy || count === 0} onClick={send}>
                Send Round · {count} · {formatTaka(total)}
              </button>
            </>
          );
        }}
      </Loaded>
    </section>
  );
}

/** A Menu Item's Option Groups to answer before it is added; it can't be added until every required one is. */
function OptionsPicker({ item, onAdd, onCancel }: { item: MenuItem; onAdd: (optionIds: string[]) => void; onCancel: () => void }) {
  const [picks, setPicks] = useState<string[]>([]);
  const withPicks = picked(item, picks);

  return (
    <div className="options-picker">
      {item.optionGroups.map((group) => {
        const inGroup = picks.filter((id) => group.options.some((o) => o.id === id));
        const full = inGroup.length >= mostPicks(group);

        return (
          <fieldset key={group.id}>
            <legend>
              {inLanguage(group.name, "en")}
              {group.required && " (required)"}
            </legend>
            {group.options.map((option) => {
              const on = picks.includes(option.id);
              const others = picks.filter((id) => !group.options.some((o) => o.id === id));

              return (
                <label key={option.id}>
                  <input
                    type={group.pickSeveral ? "checkbox" : "radio"}
                    name={`${item.id}-${group.id}`}
                    checked={on}
                    disabled={group.pickSeveral && !on && full}
                    onChange={(e) =>
                      setPicks(
                        !group.pickSeveral
                          ? [...others, option.id]
                          : e.target.checked
                            ? [...picks, option.id]
                            : picks.filter((id) => id !== option.id),
                      )
                    }
                  />
                  {inLanguage(option.name, "en")}
                  {option.priceAdditionPoisha > 0 && ` +${formatTaka(option.priceAdditionPoisha)}`}
                </label>
              );
            })}
          </fieldset>
        );
      })}
      <button type="button" disabled={!withPicks.complete} onClick={() => onAdd(withPicks.options.map((o) => o.id))}>
        Add · {formatTaka(withPicks.unitPricePoisha)}
      </button>
      <button type="button" className="link" onClick={onCancel}>
        Cancel
      </button>
    </div>
  );
}
