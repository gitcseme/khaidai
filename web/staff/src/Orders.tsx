import { useCallback, useState, type FormEvent } from "react";
import {
  formatTaka,
  getOrderBill,
  getOrdersList,
  inLanguage,
  type OrderRow,
  type StaffMe,
} from "@khaidai/api-client";
import { Loaded, useScreenData } from "./outcomes";

type Range = { from: string; to: string };

/** Restaurants are in Bangladesh: the list's days and times are its, whatever the device's own time zone. */
const RESTAURANT_TIME_ZONE = "Asia/Dhaka";

const clockTime = (at: string) =>
  new Date(at).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit", timeZone: RESTAURANT_TIME_ZONE });

/** The calendar day, "YYYY-MM-DD" in Bangladesh, that the moment `at` falls on. */
const dayOf = (at: string) => new Intl.DateTimeFormat("en-CA", { timeZone: RESTAURANT_TIME_ZONE }).format(new Date(at));

/**
 * The Orders by the day they completed, the latest day first, keeping their order within a day. Orders in progress
 * belong to `today`.
 */
function byDay(orders: OrderRow[], today: string): [string, OrderRow[]][] {
  const days = new Map<string, OrderRow[]>();
  for (const order of orders) {
    const day = order.completedAt ? dayOf(order.completedAt) : today;
    days.set(day, [...(days.get(day) ?? []), order]);
  }

  return [...days].sort(([a], [b]) => b.localeCompare(a));
}

function OrderList({ orders }: { orders: OrderRow[] }) {
  return (
    <ul className="order-list">
      {orders.map((order) => (
        <OrderListRow key={order.orderId} order={order} />
      ))}
    </ul>
  );
}

/** The day before `day`, both "YYYY-MM-DD". */
const dayBefore = (day: string) => new Date(Date.parse(`${day}T00:00:00Z`) - 86_400_000).toISOString().slice(0, 10);

const describeRange = (range: Range, today: string | null) =>
  range.from === range.to
    ? range.from === today
      ? "Today"
      : today && range.from === dayBefore(today)
        ? "Yesterday"
        : range.from
    : `${range.from} to ${range.to}`;

/**
 * The Orders list, for Owners and Managers: the Orders whose Bill was paid on each calendar day (Bangladesh time), with
 * how many and what they came to at the top. Today also shows the Orders in progress; Cleared Tables show as not paid
 * and count toward nothing. Owners pick Today, Yesterday or any range; Managers see Today. Tapping an Order opens its
 * Bill.
 */
export function Orders({ me }: { me: StaffMe }) {
  const anyDay = me.roles.includes("Owner");
  const [range, setRange] = useState<Range | null>(null);
  const [today, setToday] = useState<string | null>(null);
  const load = useCallback(async () => {
    const outcome = await getOrdersList(range ?? undefined);
    if (outcome.kind === "ok" && range === null) {
      setToday(outcome.value.to);
    }

    return outcome;
  }, [range]);
  const { state, reload } = useScreenData(load);

  return (
    <main className="orders">
      <h1>Orders</h1>
      {anyDay && <RangePicker today={today} onPick={setRange} />}
      <button type="button" className="link" onClick={() => void reload()}>
        Reload
      </button>
      <Loaded state={state} loading="Loading the Orders…">
        {(list) => (
          <>
            <p className="orders-summary" data-testid="orders-summary">
              {describeRange(list, today)} · {list.count} paid {list.count === 1 ? "Order" : "Orders"} ·{" "}
              {formatTaka(list.totalPoisha)}
            </p>
            {list.orders.length === 0 ? (
              <p className="empty">No Orders on these days.</p>
            ) : list.from === list.to ? (
              <OrderList orders={list.orders} />
            ) : (
              byDay(list.orders, today ?? list.to).map(([day, orders]) => (
                <section key={day} aria-label={day}>
                  <h2>{day}</h2>
                  <OrderList orders={orders} />
                </section>
              ))
            )}
          </>
        )}
      </Loaded>
    </main>
  );
}

/** Today, Yesterday, or the days from one date to another; Owners only. */
function RangePicker({ today, onPick }: { today: string | null; onPick: (range: Range | null) => void }) {
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");

  const pick = (e: FormEvent) => {
    e.preventDefault();
    onPick({ from, to: to || from });
  };

  return (
    <div className="range">
      <button type="button" onClick={() => onPick(null)}>
        Today
      </button>
      <button type="button" disabled={!today} onClick={() => today && onPick({ from: dayBefore(today), to: dayBefore(today) })}>
        Yesterday
      </button>
      <form onSubmit={pick} className="range-form">
        <label>
          From
          <input type="date" required value={from} onChange={(e) => setFrom(e.target.value)} />
        </label>
        <label>
          To
          <input type="date" value={to} onChange={(e) => setTo(e.target.value)} />
        </label>
        <button type="submit">Show</button>
      </form>
    </div>
  );
}

const STATUS_WORDS = { InProgress: "In progress", Cleared: "Cleared, not paid", Reopened: "Reopened, not paid again" };

/** One Order: when it completed, its Table, Bill number, total and how it was paid; tapping it opens its Bill. */
function OrderListRow({ order }: { order: OrderRow }) {
  const [open, setOpen] = useState(false);
  const label = [
    order.billNumber !== null ? `Bill No. ${order.billNumber}` : null,
    `Table ${order.table}`,
    order.completedAt ? clockTime(order.completedAt) : null,
    order.status === "Paid" ? order.paymentMethods.join(" + ") : STATUS_WORDS[order.status],
    order.status === "InProgress" ? `${formatTaka(order.totalPoisha)} so far` : formatTaka(order.totalPoisha),
  ]
    .filter(Boolean)
    .join(" · ");

  return (
    <li className={`order-row ${order.status}`} data-testid="order-row">
      <button type="button" className="order-row-button" aria-expanded={open} onClick={() => setOpen(!open)}>
        {label}
      </button>
      {open && <OrderBill orderId={order.orderId} />}
    </li>
  );
}

/** The Order's Bill: its items, what it comes to, and the Payments taken toward it. */
function OrderBill({ orderId }: { orderId: string }) {
  const load = useCallback(() => getOrderBill(orderId), [orderId]);
  const { state } = useScreenData(load);

  return (
    <section className="order-bill" aria-label="Bill">
      <Loaded state={state} loading="Loading the Bill…">
        {({ bill, payments }) => (
          <>
            {bill.lines.length === 0 ? (
              <p className="empty">No items.</p>
            ) : (
              <ul className="bill-lines">
                {bill.lines.map((line, index) => (
                  <li key={index} data-testid="bill-line">
                    {line.quantity}× {inLanguage(line.name, "en")}
                    {line.options.length > 0 && ` (${line.options.map((o) => inLanguage(o, "en")).join(", ")})`} ·{" "}
                    {formatTaka(line.totalPoisha)}
                  </li>
                ))}
              </ul>
            )}
            {bill.discountPoisha > 0 && <p>Discount −{formatTaka(bill.discountPoisha)}</p>}
            {bill.serviceChargePoisha > 0 && <p>Service charge {formatTaka(bill.serviceChargePoisha)}</p>}
            {bill.vatPoisha > 0 && (
              <p>
                VAT {bill.vatPercent}%{bill.pricesIncludeVat ? " (included)" : ""} {formatTaka(bill.vatPoisha)}
              </p>
            )}
            <p className="bill-total" data-testid="order-bill-total">
              Total {formatTaka(bill.totalPoisha)}
            </p>
            {payments.length > 0 && (
              <ul className="payments">
                {payments.map((payment, index) => (
                  <li key={index}>
                    {payment.method} {formatTaka(payment.amountPoisha)} · {payment.by} · {clockTime(payment.paidAt)}
                  </li>
                ))}
              </ul>
            )}
          </>
        )}
      </Loaded>
    </section>
  );
}
