import { useCallback, useEffect, useState, type ReactNode } from "react";
import {
  applyDiscount,
  clearTable,
  getJoinedPhones,
  getTables,
  moveOrder,
  newTableCode,
  removePhone,
  reopenBill,
  stepUp,
  type Outcome,
  type StaffMe,
  type StaffTableOrder,
} from "@khaidai/api-client";
import { Field, Problem, useSubmit } from "./forms";
import { Loaded, useScreenData } from "./outcomes";
import { ReopenedBill } from "./Payments";
import { pathOf } from "./routes";

/** Taka as typed ("100" or "100.50") in poisha; NaN when it isn't an amount. */
const toPoisha = (taka: string) => (/^\d+(\.\d{1,2})?$/.test(taka.trim()) ? Math.round(Number(taka) * 100) : NaN);

/**
 * Asks why and for the PIN again, as for every sensitive action, then does it with `act`. `what` names the action
 * on its button; `children` are any fields it asks for besides the reason.
 */
function ReasonAndPin({
  what,
  act,
  onDone,
  onCancel,
  children,
}: {
  what: string;
  act: (reason: string) => Promise<Outcome<void>>;
  onDone: () => void | Promise<void>;
  onCancel: () => void;
  children?: ReactNode;
}) {
  const { error, busy, submit } = useSubmit();
  const [reason, setReason] = useState("");
  const [pin, setPin] = useState("");

  return (
    <form
      className="sensitive"
      onSubmit={(e) =>
        void submit(
          e,
          async () => {
            const steppedUp = await stepUp(pin);

            return steppedUp.kind === "ok" ? act(reason) : steppedUp;
          },
          onDone,
        )
      }
    >
      {children}
      <Field label="Reason">
        <input required maxLength={200} value={reason} onChange={(e) => setReason(e.target.value)} />
      </Field>
      <Field label="Your PIN">
        <input
          type="password"
          inputMode="numeric"
          autoComplete="off"
          maxLength={4}
          value={pin}
          required
          onChange={(e) => setPin(e.target.value)}
        />
      </Field>
      <Problem error={error} />
      <div className="actions">
        <button type="submit" className="danger" disabled={busy}>
          {what}
        </button>
        <button type="button" className="link" onClick={onCancel}>
          Cancel
        </button>
      </div>
    </form>
  );
}

type Opened = "discount" | "clear" | "reopen" | "move" | null;

/**
 * What Managers and Cashiers do to a Table and its Order, for those whose Roles allow them; the server checks each
 * again. Managers and Owners apply a Discount, Clear the Table, reopen its last paid Bill and give it a new Table Code; Cashiers,
 * Managers and Owners move its Order to a free Table, remove a stranger's phone and settle a reopened Bill.
 */
export function TableActions({ order, me, reload }: { order: StaffTableOrder; me: StaffMe; reload: () => Promise<void> }) {
  const manages = me.permissions.includes("RunTheRestaurant");
  const counter = me.permissions.includes("PaymentsAndPhones");
  const [opened, setOpened] = useState<Opened>(null);
  const [told, setTold] = useState<string | null>(null);
  const { error, busy, run } = useSubmit();
  const close = () => setOpened(null);
  const done = (what: string) => async () => {
    setOpened(null);
    setTold(what);
    await reload();
  };

  if (!manages && !counter) {
    return null;
  }

  return (
    <>
      <section className="panel table-actions" aria-label="Table actions">
        <h2>Table actions</h2>
        {told && (
          <p className="done" role="status">
            {told}
          </p>
        )}
        <Problem error={error} />

        {order.orderId && opened === null && (
          <div className="buttons">
            {manages && (
              <button type="button" onClick={() => setOpened("discount")}>
                Discount
              </button>
            )}
            {counter && (
              <button type="button" onClick={() => setOpened("move")}>
                Move to another Table
              </button>
            )}
            {manages && (
              <button type="button" className="danger" onClick={() => setOpened("clear")}>
                Clear Table
              </button>
            )}
          </div>
        )}

        {opened === null && manages && (
          <div className="buttons">
            <button
              type="button"
              disabled={busy}
              onClick={() =>
                void run(
                  () => newTableCode(order.tableId),
                  (table) => setTold(`Table ${order.table}'s new Table Code: ${table.code}`),
                )
              }
            >
              New Table Code
            </button>
            {order.lastPaidBill && (
              <button type="button" onClick={() => setOpened("reopen")}>
                Reopen Bill No. {order.lastPaidBill.number}
              </button>
            )}
          </div>
        )}

        {opened === "discount" && order.orderId && (
          <DiscountForm orderId={order.orderId} onDone={done("Discount applied.")} onCancel={close} />
        )}

        {opened === "clear" && order.orderId && (
          <ReasonAndPin
            what={`Clear Table ${order.table}`}
            act={(reason) => clearTable(order.tableId, reason)}
            onDone={done(`Table ${order.table} cleared. It has a new Table Code.`)}
            onCancel={close}
          >
            <p className="hint">The Order closes without payment and without a Bill number.</p>
          </ReasonAndPin>
        )}

        {opened === "reopen" && order.lastPaidBill && (
          <ReasonAndPin
            what={`Reopen Bill No. ${order.lastPaidBill.number}`}
            act={(reason) => reopenBill(order.lastPaidBill!.orderId, reason)}
            onDone={done(`Bill No. ${order.lastPaidBill.number} reopened. Settle it again below.`)}
            onCancel={close}
          >
            <p className="hint">It keeps its number. Its Payments no longer count: take them again.</p>
          </ReasonAndPin>
        )}

        {opened === "move" && <MoveOrder order={order} onCancel={close} />}

        {counter && order.orderId && <Phones order={order} />}
      </section>

      {counter &&
        order.reopenedBills.map((reopened) => <ReopenedBill key={reopened.orderId} reopened={reopened} onSettled={reload} />)}
    </>
  );
}

/** A Discount on the whole Bill: a percentage or a fixed amount, with a reason and the PIN again. */
function DiscountForm({ orderId, onDone, onCancel }: { orderId: string; onDone: () => Promise<void>; onCancel: () => void }) {
  const [kind, setKind] = useState<"percent" | "amount">("percent");
  const [value, setValue] = useState("");

  return (
    <ReasonAndPin
      what="Apply Discount"
      act={(reason) =>
        applyDiscount(orderId, {
          percent: kind === "percent" ? Number(value) : null,
          amountPoisha: kind === "amount" ? toPoisha(value) : null,
          reason,
        })
      }
      onDone={onDone}
      onCancel={onCancel}
    >
      <fieldset className="methods">
        <legend>Discount by</legend>
        <label className="check">
          <input type="radio" name="discount-kind" checked={kind === "percent"} onChange={() => setKind("percent")} />
          Percentage
        </label>
        <label className="check">
          <input type="radio" name="discount-kind" checked={kind === "amount"} onChange={() => setKind("amount")} />
          Fixed amount
        </label>
      </fieldset>
      <Field label={kind === "percent" ? "Discount (%)" : "Discount (Tk)"}>
        <input inputMode="decimal" required value={value} onChange={(e) => setValue(e.target.value)} />
      </Field>
    </ReasonAndPin>
  );
}

/** Moving the Order to a free Table; the Guests' phones follow it, and this screen goes with it. */
function MoveOrder({ order, onCancel }: { order: StaffTableOrder; onCancel: () => void }) {
  const { state } = useScreenData(getTables);
  const [to, setTo] = useState("");
  const { error, busy, run } = useSubmit();

  return (
    <Loaded state={state} loading="Loading the Tables…">
      {(tables) => (
        <form
          className="sensitive"
          onSubmit={(e) => {
            e.preventDefault();
            void run(
              () => moveOrder(order.tableId, to),
              () => location.assign(pathOf({ name: "tableOrder", tableId: to })),
            );
          }}
        >
          <Field label="Move to">
            <select required value={to} onChange={(e) => setTo(e.target.value)}>
              <option value="">Pick a free Table…</option>
              {tables
                .filter((t) => t.id !== order.tableId)
                .map((t) => (
                  <option key={t.id} value={t.id}>
                    Table {t.label}
                  </option>
                ))}
            </select>
          </Field>
          <Problem error={error} />
          <div className="actions">
            <button type="submit" disabled={busy}>
              Move Order
            </button>
            <button type="button" className="link" onClick={onCancel}>
              Cancel
            </button>
          </div>
        </form>
      )}
    </Loaded>
  );
}

/** The phones joined to the Table's Order, each removable with a reason and the PIN again. */
function Phones({ order }: { order: StaffTableOrder }) {
  const load = useCallback(() => getJoinedPhones(order.tableId), [order.tableId]);
  const { state, reload } = useScreenData(load);
  const [removing, setRemoving] = useState<string | null>(null);

  // The phones change with the Order: reload whenever it does.
  useEffect(() => {
    void reload();
  }, [order, reload]);

  return (
    <div className="phones">
      <h3>Phones at this Table</h3>
      <Loaded state={state} loading="Loading the phones…">
        {(phones) =>
          phones.length === 0 ? (
            <p className="empty">No phones joined.</p>
          ) : (
            <ul>
              {phones.map((phone) => (
                <li key={phone.id} data-testid="joined-phone">
                  {phone.name}
                  {removing === phone.id ? (
                    <ReasonAndPin
                      what={`Remove ${phone.name}'s phone`}
                      act={(reason) => removePhone(order.tableId, phone.id, reason)}
                      onDone={async () => {
                        setRemoving(null);
                        await reload();
                      }}
                      onCancel={() => setRemoving(null)}
                    />
                  ) : (
                    <button type="button" className="link danger" aria-label={`Remove ${phone.name}'s phone`} onClick={() => setRemoving(phone.id)}>
                      Remove
                    </button>
                  )}
                </li>
              ))}
            </ul>
          )
        }
      </Loaded>
    </div>
  );
}
