import { useCallback, useEffect, useState, type FormEvent } from "react";
import {
  formatTaka,
  getOrderBill,
  getStaffBill,
  recordOrderPayment,
  recordPayment,
  type Outcome,
  type PaymentMethod,
  type PaymentRequest,
  type PaymentResult,
  type StaffBill,
  type StaffTableOrder,
  type TableBillRef,
} from "@khaidai/api-client";
import { Field, Problem, useSubmit } from "./forms";
import { Loaded, useScreenData } from "./outcomes";

const clockTime = (at: string) => new Date(at).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });

/** Taka as typed ("420" or "420.50") in poisha; NaN when it isn't an amount. */
const toPoisha = (taka: string) => (/^\d+(\.\d{1,2})?$/.test(taka.trim()) ? Math.round(Number(taka) * 100) : NaN);

const toTaka = (poisha: number) => (poisha % 100 === 0 ? String(poisha / 100) : (poisha / 100).toFixed(2));

/**
 * Settling the Table's Bill at the counter, for Cashiers, Managers and Owners: what it comes to, the Payments taken
 * so far (cash or card) and what is still owed. The Payment that reaches the total pays the Bill: it gets its Bill
 * number, the Order closes, and the Table gets a new Table Code. It reloads with the Order, on every hint.
 */
export function SettleBill({ order }: { order: StaffTableOrder }) {
  const load = useCallback(() => getStaffBill(order.tableId), [order.tableId]);
  const { state, reload } = useScreenData(load);
  const [paid, setPaid] = useState<PaymentResult | null>(null);

  useEffect(() => {
    void reload();
  }, [order, reload]);

  return (
    <section className="panel settle-bill" aria-label="Bill and Payments">
      <h2>Bill and Payments</h2>
      {paid && (
        <p className="done" role="status">
          Bill No. {paid.billNumber} paid. Table {order.table}'s new Table Code: {paid.newTableCode}
        </p>
      )}
      <Loaded state={state} loading="Loading the Bill…">
        {(bill) =>
          bill.bill.totalPoisha === 0 ? (
            <p className="empty">Nothing to pay.</p>
          ) : (
            <PaymentForm
              key={bill.owedPoisha}
              bill={bill}
              pay={(payment) => recordPayment(order.tableId, payment)}
              onPaid={setPaid}
              onRecorded={reload}
            />
          )
        }
      </Loaded>
    </section>
  );
}

/**
 * A Bill a Manager reopened, by its number: no Table holds it any more, so it is settled here, by its Order. The
 * Payment that reaches the total settles it again under the same number.
 */
export function ReopenedBill({ reopened, onSettled }: { reopened: TableBillRef; onSettled: () => Promise<void> }) {
  const load = useCallback(() => getOrderBill(reopened.orderId), [reopened.orderId]);
  const { state, reload } = useScreenData(load);

  return (
    <section className="panel settle-bill" aria-label={`Reopened Bill No. ${reopened.number}`}>
      <h2>Reopened Bill No. {reopened.number}</h2>
      <Loaded state={state} loading="Loading the Bill…">
        {(bill) => (
          <PaymentForm
            key={bill.owedPoisha}
            bill={bill}
            pay={(payment) => recordOrderPayment(reopened.orderId, payment)}
            onPaid={() => void onSettled()}
            onRecorded={reload}
          />
        )}
      </Loaded>
    </section>
  );
}

function PaymentForm({
  bill,
  pay,
  onPaid,
  onRecorded,
}: {
  bill: StaffBill;
  pay: (payment: PaymentRequest) => Promise<Outcome<PaymentResult>>;
  onPaid: (result: PaymentResult) => void;
  onRecorded: () => Promise<void>;
}) {
  const [method, setMethod] = useState<PaymentMethod>("Cash");
  const [amount, setAmount] = useState(toTaka(bill.owedPoisha));
  const [challan, setChallan] = useState("");
  const [buyerName, setBuyerName] = useState("");
  const [buyerBin, setBuyerBin] = useState("");
  const { error, busy, submit } = useSubmit();

  const record = (e: FormEvent) =>
    void submit(
      e,
      () =>
        pay({
          method,
          amountPoisha: toPoisha(amount),
          vatChallanNumber: challan.trim() || null,
          buyerName: buyerName.trim() || null,
          buyerBin: buyerBin.trim() || null,
        }),
      async (result) => {
        if (result.paid) {
          onPaid(result);
        }

        await onRecorded();
      },
    );

  return (
    <>
      {bill.bill.discountPoisha > 0 && (
        <p className="discount" data-testid="bill-discount">
          Discount −{formatTaka(bill.bill.discountPoisha)} · {bill.discountReason}
        </p>
      )}
      <p className="bill-total" data-testid="bill-owed">
        Total {formatTaka(bill.bill.totalPoisha)} · paid {formatTaka(bill.paidPoisha)} · owed {formatTaka(bill.owedPoisha)}
      </p>
      {bill.payments.length > 0 && (
        <ul className="payments">
          {bill.payments.map((payment, index) => (
            <li key={index} data-testid="payment">
              {payment.method} {formatTaka(payment.amountPoisha)} · {payment.by} · {clockTime(payment.paidAt)}
            </li>
          ))}
        </ul>
      )}
      <form onSubmit={record}>
        <fieldset className="methods">
          <legend>Paid by</legend>
          {(["Cash", "Card"] as const).map((m) => (
            <label key={m} className="check">
              <input type="radio" name="method" checked={method === m} onChange={() => setMethod(m)} />
              {m}
            </label>
          ))}
        </fieldset>
        <Field label="Amount (Tk)">
          <input inputMode="decimal" required value={amount} onChange={(e) => setAmount(e.target.value)} />
        </Field>
        <Field label="VAT challan number (optional)">
          <input maxLength={40} value={challan} onChange={(e) => setChallan(e.target.value)} />
        </Field>
        <Field label={bill.buyerRequired ? "Buyer's name (required over Tk 25,000)" : "Buyer's name (optional)"}>
          <input maxLength={100} value={buyerName} onChange={(e) => setBuyerName(e.target.value)} />
        </Field>
        <Field label={bill.buyerRequired ? "Buyer's BIN (required over Tk 25,000)" : "Buyer's BIN (optional)"}>
          <input inputMode="numeric" value={buyerBin} onChange={(e) => setBuyerBin(e.target.value)} />
        </Field>
        <Problem error={error} />
        <button type="submit" disabled={busy}>
          Record Payment
        </button>
      </form>
    </>
  );
}
