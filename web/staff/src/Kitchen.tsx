import { useCallback, useEffect, useState } from "react";
import { HubConnectionBuilder, HubConnectionState } from "@microsoft/signalr";
import {
  acceptRound,
  changeEta,
  ETA_PRESETS,
  getKitchenMenu,
  getKitchenRounds,
  inLanguage,
  LIVE_HUB_PATH,
  markReady,
  setSoldOut,
  stepUp,
  undoRound,
  VOID_REASONS,
  voidRound,
  type KitchenRound,
  type KitchenUndo,
  type Outcome,
  type SoldOutCategory,
  type VoidReason,
} from "@khaidai/api-client";
import { Problem, useSubmit } from "./forms";
import { Loaded, useScreenData, type Loadable } from "./outcomes";
import { useShift } from "./shift";

const RING_EVERY_MS = 2500;

/** The queue as it was read, and when (by this device's clock): countdowns run on from there. */
type Queue = { rounds: KitchenRound[]; readAt: number };

async function loadQueue(): Promise<Outcome<Queue>> {
  const outcome = await getKitchenRounds();

  return outcome.kind === "ok" ? { kind: "ok", value: { rounds: outcome.value, readAt: Date.now() } } : outcome;
}

/** Seconds since `since`, ticking once a second, so countdowns move between reloads. */
function useSecondsSince(since: number | null) {
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 1000);

    return () => clearInterval(timer);
  }, []);

  return since === null ? 0 : Math.max(0, Math.floor((now - since) / 1000));
}

/**
 * The Kitchen screen, made for a wall tablet. Live updates follow "push a hint, reload the state": the hub only
 * says the queue changed, and the screen reloads it over HTTP, also after every (re)connect. New Rounds ring until
 * someone Accepts them.
 */
export function Kitchen() {
  // A failed reload is retried; only the live connection decides the Offline banner.
  // The session decides the Restaurant, so the screen never names one.
  const { state, reload } = useScreenData(loadQueue);
  const soldOut = useScreenData(getKitchenMenu);
  const reloadSoldOut = soldOut.reload;
  const [connected, setConnected] = useState(false);
  const shift = useShift();

  useEffect(() => {
    let disposed = false; // events from a connection this screen already closed are ignored

    const hub = new HubConnectionBuilder().withUrl(LIVE_HUB_PATH).withAutomaticReconnect().build();

    const offline = () => !disposed && setConnected(false);

    const watch = async () => {
      await hub.invoke("WatchKitchen");
      if (disposed) {
        return;
      }

      setConnected(true);
      void reload();
      void reloadSoldOut();
    };

    hub.on("changed", (hint: { topic: string }) => {
      if (!disposed) {
        void (hint.topic === "kitchen.sold-out" ? reloadSoldOut() : reload());
      }
    });
    hub.onreconnecting(offline);
    hub.onreconnected(() => void watch().catch(offline));
    hub.onclose(offline);

    hub.start().then(watch).catch(offline);

    return () => {
      disposed = true;
      if (hub.state !== HubConnectionState.Disconnected) {
        void hub.stop();
      }
    };
  }, [reload, reloadSoldOut]);

  // Every Round still waiting for the Kitchen rings, over and over, until someone Accepts it.
  const waiting = state.kind === "ok" ? state.value.rounds.filter((r) => r.status === "WaitingForKitchen").length : 0;
  const { ring } = shift;
  useEffect(() => {
    if (!shift.started || waiting === 0) {
      return;
    }

    ring();
    const timer = setInterval(ring, RING_EVERY_MS);

    return () => clearInterval(timer);
  }, [shift.started, waiting, ring]);

  const offline = !connected || !shift.networkUp;

  return (
    <main className={shift.started ? "kitchen on-shift" : "kitchen"}>
      {offline && state.kind !== "forbidden" && (
        <div className="offline" role="alert">
          Offline · new Rounds won't arrive until the connection is back
        </div>
      )}
      {shift.soundBlocked && (
        <button type="button" className="offline sound" onClick={() => void shift.unlockSound()}>
          Sound is blocked · tap here to turn it on
        </button>
      )}

      <div className="kitchen-head">
        <h1>Kitchen</h1>
        {waiting > 0 && (
          <span className="ringing" data-testid="ringing">
            🔔 {waiting} new
          </span>
        )}
      </div>

      {!shift.started && (
        // Until a tap starts the shift (again after a reload), the browser plays no sound: say so loudly.
        <div className="start-shift" role="alert">
          <p>Sound is off · new Rounds won't ring. Start the shift to turn it on and keep this screen awake.</p>
          <button type="button" onClick={() => void shift.start()}>
            Start shift
          </button>
        </div>
      )}

      <Loaded state={state} loading="Loading the queue…">
        {(queue) =>
          queue.rounds.length === 0 ? (
            <p className="empty">No Rounds yet.</p>
          ) : (
            <ul className="rounds">
              {queue.rounds.map((r) => (
                <RoundCard key={r.id} round={r} readAt={queue.readAt} reload={reload} />
              ))}
            </ul>
          )
        }
      </Loaded>

      <SoldOut state={soldOut.state} reload={reloadSoldOut} />
    </main>
  );
}

const STEP_NAMES: Record<KitchenUndo["step"], string> = {
  Accepted: "Accept",
  EtaChanged: "ETA change",
  Ready: "Ready",
};

/** One Round in the queue, with what the Kitchen can do to it where it is now. */
function RoundCard({ round, readAt, reload }: { round: KitchenRound; readAt: number; reload: () => Promise<void> }) {
  const { error, busy, run } = useSubmit();
  const [voiding, setVoiding] = useState(false);
  const elapsed = useSecondsSince(readAt);
  const act = useCallback((call: () => Promise<Outcome<void>>) => void run(call, reload), [run, reload]);

  const minutesLeft = round.readyInSeconds === null ? 0 : Math.ceil((round.readyInSeconds - elapsed) / 60);
  const undoLeft = round.undo?.secondsLeft === null ? null : (round.undo?.secondsLeft ?? 0) - elapsed;
  const canUndo = round.undo !== null && (undoLeft === null || undoLeft > 0);

  return (
    <li className={`round ${round.status}`} data-testid="kitchen-round">
      <div className="head">
        <b>Table {round.table}</b>
        <span>{new Date(round.sentAt).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" })}</span>
      </div>
      <div className="meta">
        <span className={`state ${round.status}`}>
          {round.status === "WaitingForKitchen"
            ? "New"
            : round.status === "Cooking"
              ? minutesLeft > 0
                ? `Cooking · ~${minutesLeft} min`
                : "Cooking · past its ETA"
              : round.status === "Ready"
                ? "Ready"
                : `Voided · ${VOID_REASONS.find((v) => v.reason === round.voidReason)?.label ?? ""}`}
        </span>
        {round.by && <small>by {round.by}</small>}
      </div>

      {round.lines.map((l, i) => (
        <div key={i} className="line">
          {l.quantity}× {l.name}
          {l.options.length > 0 && <div className="options">{l.options.join(" · ")}</div>}
          {l.note && <div className="note">“{l.note}”</div>}
        </div>
      ))}

      <Problem error={error} />

      {round.status === "WaitingForKitchen" && !voiding && (
        <div className="actions">
          {ETA_PRESETS.map((eta) => (
            <button key={eta} type="button" className="accept" disabled={busy} onClick={() => act(() => acceptRound(round.id, eta))}>
              Accept · {eta} min
            </button>
          ))}
          <button type="button" className="link danger" disabled={busy} onClick={() => setVoiding(true)}>
            Void Round
          </button>
        </div>
      )}

      {round.status === "WaitingForKitchen" && voiding && (
        <VoidForm roundId={round.id} onDone={() => setVoiding(false)} reload={reload} />
      )}

      {round.status === "Cooking" && (
        <div className="actions">
          <button type="button" className="ready" disabled={busy} onClick={() => act(() => markReady(round.id))}>
            Ready
          </button>
          {ETA_PRESETS.filter((eta) => eta !== round.etaMinutes).map((eta) => (
            <button key={eta} type="button" className="eta" disabled={busy} onClick={() => act(() => changeEta(round.id, eta))}>
              New ETA · {eta} min
            </button>
          ))}
        </div>
      )}

      {canUndo && round.undo && (
        <button type="button" className="undo" disabled={busy} onClick={() => act(() => undoRound(round.id))}>
          Undo {STEP_NAMES[round.undo.step]}
          {undoLeft !== null && ` (${undoLeft}s)`}
        </button>
      )}
    </li>
  );
}

/** Voiding a whole Round before Accepting it: a reason from the list, and the PIN again, as for every Void. */
function VoidForm({ roundId, onDone, reload }: { roundId: string; onDone: () => void; reload: () => Promise<void> }) {
  const { error, busy, submit } = useSubmit();
  const [reason, setReason] = useState<VoidReason | "">("");
  const [pin, setPin] = useState("");

  return (
    <form
      className="void"
      onSubmit={(e) =>
        void submit(
          e,
          async () => {
            const steppedUp = await stepUp(pin);

            return steppedUp.kind === "ok" && reason ? voidRound(roundId, reason) : steppedUp;
          },
          async () => {
            onDone();
            await reload();
          },
        )
      }
    >
      <label>
        Reason
        <select value={reason} required onChange={(e) => setReason(e.target.value as VoidReason)}>
          <option value="">Pick a reason…</option>
          {VOID_REASONS.map((v) => (
            <option key={v.reason} value={v.reason}>
              {v.label}
            </option>
          ))}
        </select>
      </label>
      <label>
        Your PIN
        <input
          type="password"
          inputMode="numeric"
          autoComplete="off"
          maxLength={4}
          value={pin}
          required
          onChange={(e) => setPin(e.target.value)}
        />
      </label>
      <Problem error={error} />
      <div className="actions">
        <button type="submit" className="danger" disabled={busy}>
          Void Round
        </button>
        <button type="button" className="link" onClick={onDone}>
          Keep it
        </button>
      </div>
    </form>
  );
}

/**
 * Marking Menu Items Sold Out: Guests see them greyed, "Sold out today", and can't order them. Sold Out resets by
 * itself at the Restaurant's business-day cut-off, so tomorrow starts clean.
 */
function SoldOut({ state, reload }: { state: Loadable<SoldOutCategory[]>; reload: () => Promise<void> }) {
  const { error, busy, run } = useSubmit();

  return (
    <details className="sold-out">
      <summary>Sold Out</summary>
      <Problem error={error} />
      <Loaded state={state} loading="Loading the Menu…">
        {(categories) => (
          <div className="sold-out-menu">
            {categories.map((category) => (
              <section key={category.id}>
                <h2>{inLanguage(category.name, "en")}</h2>
                {category.items.map((item) => {
                  const name = inLanguage(item.name, "en");

                  return (
                    <div key={item.id} className={item.soldOut ? "sold-out-item sold" : "sold-out-item"} data-testid="sold-out-item">
                      <span>
                        {name}
                        {item.soldOut && <em> · Sold out today</em>}
                      </span>
                      <button
                        type="button"
                        disabled={busy}
                        aria-label={item.soldOut ? `Put ${name} back on sale` : `Mark ${name} Sold Out`}
                        onClick={() => void run(() => setSoldOut(item.id, !item.soldOut), reload)}
                      >
                        {item.soldOut ? "Back on sale" : "Sold Out"}
                      </button>
                    </div>
                  );
                })}
              </section>
            ))}
          </div>
        )}
      </Loaded>
    </details>
  );
}
