import { useEffect, useState, type FormEvent } from "react";
import { HubConnectionBuilder, HubConnectionState } from "@microsoft/signalr";
import {
  addTable,
  deleteTable,
  getBillRequests,
  getTables,
  getWaiterCalls,
  goToWaiterCall,
  LIVE_HUB_PATH,
  MAX_TABLE_MESSAGE_LENGTH,
  QR_CARDS_PATH,
  sendTableMessage,
  TABLE_MESSAGE_PRESETS,
  type BillRequest,
  type Outcome,
  type StaffMe,
  type StaffTable,
  type StaffWaiterCall,
  type TableMessagePreset,
} from "@khaidai/api-client";
import { Field, Problem, useSubmit } from "./forms";
import { Loaded, useOutcome, useScreenData } from "./outcomes";
import { pathOf } from "./routes";
import { useRinging, useSound } from "./shift";

const clockTime = (at: string) => new Date(at).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });

/** What lights a Table up: its Guests asked for the Bill, or called a waiter. */
type Lights = { requests: BillRequest[]; calls: StaffWaiterCall[] };

const noLights: Lights = { requests: [], calls: [] };

async function loadLights(): Promise<Outcome<Lights>> {
  const [requests, calls] = await Promise.all([getBillRequests(), getWaiterCalls()]);
  if (requests.kind !== "ok") {
    return requests;
  }

  return calls.kind === "ok" ? { kind: "ok", value: { requests: requests.value, calls: calls.value } } : calls;
}

const lightsOff = async (): Promise<Outcome<Lights>> => ({ kind: "ok", value: noLights });

/**
 * The Tables asking for the Bill or calling a waiter, for those who answer them (Waiters, Cashiers, Managers,
 * Owners), kept live: the hub only says something changed, and the lights reload then and on every (re)connect. So
 * do the Tables' codes (`onChanged`): paying a Bill closes its Order and gives the Table a new Table Code.
 */
function useLights(answers: boolean, onChanged: () => Promise<void>) {
  const { state, reload } = useOutcome(answers ? loadLights : lightsOff);

  useEffect(() => {
    if (!answers) {
      return;
    }

    let disposed = false;
    const hub = new HubConnectionBuilder().withUrl(LIVE_HUB_PATH).withAutomaticReconnect().build();
    const watch = async () => {
      await hub.invoke("WatchBillRequests");
      if (!disposed) {
        void reload();
        void onChanged();
      }
    };

    hub.on("changed", () => {
      if (!disposed) {
        void reload();
        void onChanged();
      }
    });
    hub.onreconnected(() => void watch().catch(() => {}));
    hub.start().then(watch).catch(() => {});

    return () => {
      disposed = true;
      if (hub.state !== HubConnectionState.Disconnected) {
        void hub.stop();
      }
    };
  }, [answers, reload, onChanged]);

  return { lights: state.kind === "ok" ? state.value : noLights, reload };
}

/**
 * The Tables screen at /tables: every Role reads each Table's current Table Code, to tell the Guests seated there.
 * A Table whose Guests asked for the Bill or called a waiter lights up for Waiters, Cashiers, Managers and Owners; a
 * Waiter Call rings, over and over, until someone taps "Going". Managers and Owners also add and delete Tables and
 * print their QR cards; the server checks that again.
 */
export function Tables({ me }: { me: StaffMe }) {
  const { state, reload } = useScreenData(getTables);
  const manages = me.permissions.includes("RunTheRestaurant");
  // Waiters, Cashiers, Managers and Owners open a Table's Order, to send Rounds for its Guests.
  const serves = me.permissions.includes("SubmitRoundsForGuests");
  const answers = me.permissions.includes("WaiterCalls");
  const { lights, reload: reloadLights } = useLights(answers, reload);
  const sound = useSound();
  const ringing = lights.calls.some((c) => c.goingBy === null);
  useRinging(ringing, sound.ring);

  // "Rina is going" shows for a minute after "Going", so the team sees who took it; then the Table goes dark.
  const answeredUntil = lights.calls
    .filter((c) => c.goingAt !== null)
    .map((c) => Date.parse(c.goingAt!) + 60_000)
    .reduce((soonest, at) => Math.min(soonest, at), Infinity);
  useEffect(() => {
    if (answeredUntil === Infinity) {
      return;
    }

    const dark = setTimeout(() => void reloadLights(), Math.max(0, answeredUntil - Date.now()) + 500);

    return () => clearTimeout(dark);
  }, [answeredUntil, reloadLights]);

  return (
    <Loaded state={state} loading="Loading the Tables…">
      {(tables) => (
        <main className="tables">
          <h1>Tables</h1>
          <p className="hint">Tell Guests their Table's code when they sit down. It changes after every visit.</p>

          {answers && (!sound.unlocked || sound.blocked) && (
            // Browsers play no sound until a tap: say so, so Waiter Calls never ring unheard.
            <button type="button" className="offline sound" onClick={() => void sound.unlock()}>
              Sound is off · Waiter Calls won't ring. Tap here to turn it on.
            </button>
          )}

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
                <TableRow
                  key={table.id}
                  table={table}
                  request={lights.requests.find((r) => r.tableId === table.id)}
                  call={lights.calls.find((c) => c.tableId === table.id)}
                  onGoing={reloadLights}
                  manages={manages}
                  serves={serves}
                  onDeleted={reload}
                />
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
  request,
  call,
  onGoing,
  manages,
  serves,
  onDeleted,
}: {
  table: StaffTable;
  /** Set when its Guests asked for the Bill. */
  request: BillRequest | undefined;
  /** Set while its Waiter Call rings, and for a minute after someone tapped "Going". */
  call: StaffWaiterCall | undefined;
  onGoing: () => Promise<void>;
  manages: boolean;
  serves: boolean;
  onDeleted: () => Promise<void>;
}) {
  const [confirming, setConfirming] = useState(false);
  const [messaging, setMessaging] = useState(false);
  const { error, busy, run } = useSubmit();
  // Answered or not (someone may have been quicker), the lights reload to show who is going.
  const going = async (callId: string) => {
    await run(() => goToWaiterCall(callId));
    await onGoing();
  };
  const ringing = call !== undefined && call.goingBy === null;

  return (
    <li className={ringing ? "table-code lit ringing" : request ? "table-code lit" : "table-code"} data-testid="table">
      {call && (
        <span className="called" role="status">
          {ringing ? (
            <>
              <span aria-hidden="true">🔔</span> Waiter called by {call.by} · {clockTime(call.calledAt)}
              <button type="button" disabled={busy} aria-label={`Going to Table ${table.label}`} onClick={() => void going(call.id)}>
                Going
              </button>
            </>
          ) : (
            <>{call.goingBy} is going</>
          )}
        </span>
      )}
      {request && (
        <span className="asked" role="status">
          Bill requested · {clockTime(request.billRequestedAt)}
        </span>
      )}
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
        {" · "}
        <button
          type="button"
          className="link"
          aria-expanded={messaging}
          aria-label={`Message Table ${table.label}`}
          onClick={() => setMessaging(!messaging)}
        >
          Message
        </button>
      </span>
      <span className="code" aria-label={`Table Code for Table ${table.label}`}>
        {table.code}
      </span>
      {messaging && <TableMessageComposer table={table} onClose={() => setMessaging(false)} />}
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

const PRESETS = Object.keys(TABLE_MESSAGE_PRESETS) as TableMessagePreset[];

/**
 * Sends a Table Message to every phone at the Table: one tap on a preset, or a short text. Guests read each preset in
 * their own language and can't reply. The server allows 5 to a Table every 10 minutes, and says how long to wait.
 */
function TableMessageComposer({ table, onClose }: { table: StaffTable; onClose: () => void }) {
  const [text, setText] = useState("");
  const [sent, setSent] = useState<string | null>(null);
  const { error, busy, run } = useSubmit();

  // What was sent shows until the next send, so Staff see it went.
  const send = (message: { preset: TableMessagePreset } | { text: string }, said: string) => {
    setSent(null);

    return run(
      () => sendTableMessage(table.id, message),
      () => setSent(said),
    );
  };

  const sendText = (e: FormEvent) => {
    e.preventDefault();
    void send({ text }, text.trim()).then((outcome) => outcome.kind === "ok" && setText(""));
  };

  return (
    <section className="table-message" aria-label={`Message Table ${table.label}`}>
      <p className="hint">Every phone at Table {table.label} shows it. Guests can't reply.</p>
      <div className="presets">
        {PRESETS.map((preset) => (
          <button
            key={preset}
            type="button"
            disabled={busy}
            onClick={() => void send({ preset }, TABLE_MESSAGE_PRESETS[preset].en)}
          >
            {TABLE_MESSAGE_PRESETS[preset].en}
          </button>
        ))}
      </div>
      <form onSubmit={sendText}>
        <Field label="Or write a message">
          <input
            required
            maxLength={MAX_TABLE_MESSAGE_LENGTH}
            placeholder={`Up to ${MAX_TABLE_MESSAGE_LENGTH} characters`}
            value={text}
            onChange={(e) => setText(e.target.value)}
          />
        </Field>
        <button type="submit" disabled={busy || text.trim() === ""}>
          Send
        </button>
        <button type="button" className="link" onClick={onClose}>
          Close
        </button>
      </form>
      {sent && (
        <p className="sent" role="status">
          Sent to Table {table.label}: “{sent}”
        </p>
      )}
      <Problem error={error} />
    </section>
  );
}
