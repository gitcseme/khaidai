import { useEffect, useState } from "react";
import { HubConnectionBuilder, HubConnectionState } from "@microsoft/signalr";
import { getKitchenRounds, LIVE_HUB_PATH } from "@khaidai/api-client";
import { Loaded, useScreenData } from "./outcomes";

/**
 * The Kitchen screen. Live updates follow "push a hint, reload the state": the hub only says
 * the queue changed, and the screen reloads it over HTTP, also after every (re)connect.
 */
export function Kitchen() {
  // A failed reload is retried; only the live connection decides the Offline banner.
  // The session decides the Restaurant, so the screen never names one.
  const { state, reload } = useScreenData(getKitchenRounds);
  const [online, setOnline] = useState(false);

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
    <main>
      {!online && state.kind !== "forbidden" && (
        <div className="offline">Offline · new Rounds won't arrive until the connection is back</div>
      )}

      <h1>Kitchen</h1>

      <Loaded state={state} loading="Loading the queue…">
        {(rounds) =>
          rounds.length === 0 ? (
            <p className="empty">No Rounds yet.</p>
          ) : (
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
                      {l.options.length > 0 && <div className="options">{l.options.join(" · ")}</div>}
                      {l.note && <div className="note">“{l.note}”</div>}
                    </div>
                  ))}
                </li>
              ))}
            </ul>
          )
        }
      </Loaded>
    </main>
  );
}
