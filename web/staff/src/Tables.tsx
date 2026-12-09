import { useState, type FormEvent } from "react";
import {
  addTable,
  deleteTable,
  getTables,
  QR_CARDS_PATH,
  type StaffMe,
  type StaffTable,
} from "@khaidai/api-client";
import { Field, Problem, useSubmit } from "./forms";
import { Loaded, useScreenData } from "./outcomes";
import { pathOf } from "./routes";

/**
 * The Tables screen at /tables: every Role reads each Table's current Table Code, to tell the Guests seated there.
 * Managers and Owners also add and delete Tables and print their QR cards; the server checks that again.
 */
export function Tables({ me }: { me: StaffMe }) {
  const { state, reload } = useScreenData(getTables);
  const manages = me.permissions.includes("RunTheRestaurant");
  // Waiters, Cashiers, Managers and Owners open a Table's Order, to send Rounds for its Guests.
  const serves = me.permissions.includes("SubmitRoundsForGuests");

  return (
    <Loaded state={state} loading="Loading the Tables…">
      {(tables) => (
        <main className="tables">
          <h1>Tables</h1>
          <p className="hint">Tell Guests their Table's code when they sit down. It changes after every visit.</p>

          {manages && (
            <section className="panel">
              <AddTable onAdded={reload} />
              {tables.length > 0 && (
                <p>
                  <a href={QR_CARDS_PATH} download>
                    Print QR cards (PDF)
                  </a>
                </p>
              )}
            </section>
          )}

          {tables.length === 0 ? (
            <p className="empty">No Tables yet.</p>
          ) : (
            <ul className="table-codes">
              {tables.map((table) => (
                <TableRow key={table.id} table={table} manages={manages} serves={serves} onDeleted={reload} />
              ))}
            </ul>
          )}
        </main>
      )}
    </Loaded>
  );
}

function AddTable({ onAdded }: { onAdded: () => Promise<void> }) {
  const [label, setLabel] = useState("");
  const { error, busy, submit } = useSubmit();

  const add = (e: FormEvent) =>
    submit(
      e,
      () => addTable(label),
      async () => {
        setLabel("");
        await onAdded();
      },
    );

  return (
    <form onSubmit={add}>
      <Field label="Table label">
        <input required maxLength={30} placeholder="Such as 7 or Patio 2" value={label} onChange={(e) => setLabel(e.target.value)} />
      </Field>
      <Problem error={error} />
      <button type="submit" disabled={busy}>
        Add Table
      </button>
    </form>
  );
}

function TableRow({
  table,
  manages,
  serves,
  onDeleted,
}: {
  table: StaffTable;
  manages: boolean;
  serves: boolean;
  onDeleted: () => Promise<void>;
}) {
  const [confirming, setConfirming] = useState(false);
  const { error, busy, run } = useSubmit();

  return (
    <li className="table-code" data-testid="table">
      <span className="label">
        Table {table.label}
        {serves && (
          <>
            {" · "}
            <a href={pathOf({ name: "tableOrder", tableId: table.id })} aria-label={`Order at Table ${table.label}`}>
              Order
            </a>
          </>
        )}
      </span>
      <span className="code" aria-label={`Table Code for Table ${table.label}`}>
        {table.code}
      </span>
      {manages && (
        <span className="actions">
          <a href={table.shortUrl} target="_blank" rel="noreferrer">
            {table.shortUrl}
          </a>
          {confirming ? (
            <>
              <button type="button" className="link danger" disabled={busy} onClick={() => void run(() => deleteTable(table.id), onDeleted)}>
                Delete Table {table.label}: its QR code stops working
              </button>
              <button type="button" className="link" onClick={() => setConfirming(false)}>
                Keep it
              </button>
            </>
          ) : (
            <button type="button" className="link danger" onClick={() => setConfirming(true)}>
              Delete
            </button>
          )}
        </span>
      )}
      <Problem error={error} />
    </li>
  );
}
