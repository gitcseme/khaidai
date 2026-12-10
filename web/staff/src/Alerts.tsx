import { useEffect, useState } from "react";
import { HubConnectionBuilder, HubConnectionState } from "@microsoft/signalr";
import { getAlerts, LIVE_HUB_PATH, type IdleOrder, type LateRound, type LateWaiterCall } from "@khaidai/api-client";
import { Loaded, useScreenData } from "./outcomes";

/** Minutes since `since`, by this device's clock, moving on every 15 seconds. */
function useMinutesSince(since: string) {
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 15_000);

    return () => clearInterval(timer);
  }, []);

  return Math.max(0, Math.floor((now - Date.parse(since)) / 60_000));
}

const clockTime = (at: string) => new Date(at).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });

/**
 * The Alerts screen at /alerts, for Managers and Owners: the server raises Rounds the Kitchen hasn't Accepted, and
 * Waiter Calls nobody answered, within the escalation time, even when the Kitchen device is dead, and flags Idle
 * Orders. Live updates follow "push a hint, reload the state", and the screen reloads after every (re)connect too.
 */
export function Alerts() {
  const { state, reload } = useScreenData(getAlerts);
  const [connected, setConnected] = useState(false);

  useEffect(() => {
    let disposed = false; // events from a connection this screen already closed are ignored

    const hub = new HubConnectionBuilder().withUrl(LIVE_HUB_PATH).withAutomaticReconnect().build();

    const offline = () => !disposed && setConnected(false);

    const watch = async () => {
      await hub.invoke("WatchAlerts");
      if (disposed) {
        return;
      }

      setConnected(true);
      void reload();
    };

    hub.on("changed", () => !disposed && void reload());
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
  }, [reload]);

  return (
    <main className="alerts">
      {!connected && state.kind !== "forbidden" && (
        <div className="offline" role="alert">
          Offline · alerts won't arrive until the connection is back
        </div>
      )}
      <h1>Alerts</h1>

      <Loaded state={state} loading="Loading the alerts…">
        {(alerts) => (
          <>
            <section>
              <h2>Not Accepted in time</h2>
              {alerts.lateRounds.length === 0 ? (
                <p className="empty">The Kitchen has Accepted every Round in time.</p>
              ) : (
                <ul className="alert-list">
                  {alerts.lateRounds.map((round) => (
                    <LateRoundRow key={round.id} round={round} />
                  ))}
                </ul>
              )}
            </section>

            <section>
              <h2>Waiter Calls not answered</h2>
              {alerts.lateWaiterCalls.length === 0 ? (
                <p className="empty">Every Waiter Call was answered in time.</p>
              ) : (
                <ul className="alert-list">
                  {alerts.lateWaiterCalls.map((call) => (
                    <LateWaiterCallRow key={call.id} call={call} />
                  ))}
                </ul>
              )}
            </section>

            <section>
              <h2>Idle Orders</h2>
              <p className="hint">Open Orders with no new Round for a long time. Khaidai never closes them by itself.</p>
              {alerts.idleOrders.length === 0 ? (
                <p className="empty">No Idle Orders.</p>
              ) : (
                <ul className="alert-list">
                  {alerts.idleOrders.map((order) => (
                    <IdleOrderRow key={order.id} order={order} />
                  ))}
                </ul>
              )}
            </section>
          </>
        )}
      </Loaded>
    </main>
  );
}

function LateRoundRow({ round }: { round: LateRound }) {
  const waiting = useMinutesSince(round.sentAt);

  return (
    <li className="alert late" data-testid="late-round" role="alert">
      <b>Table {round.table}</b>
      <span>
        Round sent {clockTime(round.sentAt)}
        {round.by && ` by ${round.by}`} · waiting {waiting} min for the Kitchen
      </span>
    </li>
  );
}

function LateWaiterCallRow({ call }: { call: LateWaiterCall }) {
  const waiting = useMinutesSince(call.calledAt);

  return (
    <li className="alert late" data-testid="late-waiter-call" role="alert">
      <b>Table {call.table}</b>
      <span>
        Waiter called {clockTime(call.calledAt)} by {call.by} · nobody has gone for {waiting} min
      </span>
    </li>
  );
}

function IdleOrderRow({ order }: { order: IdleOrder }) {
  const idle = useMinutesSince(order.lastRoundAt);
  const hours = Math.floor(idle / 60);

  return (
    <li className="alert idle" data-testid="idle-order">
      <b>Table {order.table}</b>
      <span>
        Last Round {clockTime(order.lastRoundAt)} · no new Round for {hours > 0 ? `${hours} h ${idle % 60} min` : `${idle} min`}
      </span>
    </li>
  );
}
