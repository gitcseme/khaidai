import { useEffect, useState } from "react";
import { HubConnectionBuilder, HubConnectionState } from "@microsoft/signalr";
import {
  getKitchenMenu,
  getKitchenRounds,
  inLanguage,
  LIVE_HUB_PATH,
  setSoldOut,
  type SoldOutCategory,
} from "@khaidai/api-client";
import { Problem, useSubmit } from "./forms";
import { Loaded, useScreenData, type Loadable } from "./outcomes";

/**
 * The Kitchen screen. Live updates follow "push a hint, reload the state": the hub only says
 * the queue changed, and the screen reloads it over HTTP, also after every (re)connect.
 */
export function Kitchen() {
  // A failed reload is retried; only the live connection decides the Offline banner.
  // The session decides the Restaurant, so the screen never names one.
  const { state, reload } = useScreenData(getKitchenRounds);
  const soldOut = useScreenData(getKitchenMenu);
  const reloadSoldOut = soldOut.reload;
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

      <SoldOut state={soldOut.state} reload={reloadSoldOut} />
    </main>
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
