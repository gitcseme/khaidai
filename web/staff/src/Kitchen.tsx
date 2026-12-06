import { useCallback, useEffect, useState } from "react";
import { HubConnectionBuilder, HubConnectionState } from "@microsoft/signalr";
import { ApiError, getKitchenRounds, LIVE_HUB_PATH, type KitchenRound } from "@khaidai/api-client";

const RELOAD_RETRY_MS = 3000;

/**
 * The Kitchen screen. Live updates follow "push a hint, reload the state": the hub only says
 * the queue changed, and the screen reloads it over HTTP, also after every (re)connect.
 */
export function Kitchen({ onSignedOut }: { onSignedOut: () => void }) {
  const [rounds, setRounds] = useState<KitchenRound[]>([]);
  const [online, setOnline] = useState(false);
  const [loaded, setLoaded] = useState(false);
  const [denied, setDenied] = useState(false);

  // A failed reload is retried; only the live connection decides the Offline banner.
  // The session decides the Restaurant, so the screen never names one.
  const reload = useCallback(
    function load() {
      getKitchenRounds()
        .then((r) => {
          setRounds(r);
          setLoaded(true);
        })
        .catch((e) => {
          if (e instanceof ApiError && e.status === 401) {
            onSignedOut();
          } else if (e instanceof ApiError && e.status === 403) {
            setDenied(true);
          } else {
            setTimeout(load, RELOAD_RETRY_MS);
          }
        });
    },
    [onSignedOut],
  );

  useEffect(() => {
    let disposed = false; // events from a connection this screen already closed are ignored

    const hub = new HubConnectionBuilder().withUrl(LIVE_HUB_PATH).withAutomaticReconnect().build();

    const offline = () => !disposed && setOnline(false);

    const watch = async () => {
      await hub.invoke("WatchKitchen");
      if (disposed) {
        return;
      }

      setOnline(true);
      reload();
    };

    hub.on("changed", () => !disposed && reload());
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

  if (denied) {
    return (
      <main>
        <h1>Kitchen</h1>
        <p className="empty">The Kitchen screen needs the Kitchen, Manager or Owner Role.</p>
      </main>
    );
  }

  return (
    <main>
      {!online && <div className="offline">Offline · new Rounds won't arrive until the connection is back</div>}

      <h1>Kitchen</h1>

      {!loaded && <p className="empty">Loading the queue…</p>}
      {loaded && rounds.length === 0 && <p className="empty">No Rounds yet.</p>}

      <ul className="rounds">
        {rounds.map((r) => (
          <li key={r.id} className="round" data-testid="kitchen-round">
            <div className="head">
              <b>Table {r.table}</b>
              <span>{new Date(r.sentAt).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" })}</span>
            </div>

            {r.lines.map((l, i) => (
              <div key={i} className="line">
                {l.quantity}× {l.name}
              </div>
            ))}
          </li>
        ))}
      </ul>
    </main>
  );
}
