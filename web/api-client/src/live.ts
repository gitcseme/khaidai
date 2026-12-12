// The one module that talks to the API's live hub. Live updates follow "push a hint, reload the state": the hub only
// tells a screen that something it watches changed, and the screen reloads over HTTP. It reloads too each time it
// starts watching, first and after every reconnect, since hints sent while it was away are lost.
import { deviceTokenHeaders } from "./request";

export const LIVE_HUB_PATH = "/hubs/live";

/** What a screen can watch, and the topics of the hints each one hears. */
type Hints = {
  /** A Kitchen's Rounds, and its Menu Items marked sold out. */
  Kitchen: "kitchen.rounds" | "kitchen.sold-out";
  /** What a Manager's screen raises: late Rounds, late Waiter Calls, Idle Orders. */
  Alerts: "manager.alerts";
  /** The Rounds and what is still owed of every Table's Order. */
  TableOrders: "staff.table-orders";
  /** The Tables asking for the Bill or calling a waiter, and their Table Codes. */
  BillRequests: "staff.bill-requests" | "staff.waiter-calls" | "staff.tables";
  /** One Table's Order, as its phones share it. */
  Table: "table.order";
  /** One Plan's picks. */
  Plan: "plan.picks";
};

/** Something a screen watches: a Restaurant-wide view for signed-in Staff, or one Table or Plan by its key. */
export type Watched =
  | { what: "Kitchen" }
  | { what: "Alerts" }
  | { what: "TableOrders" }
  | { what: "BillRequests" }
  | { what: "Table"; tableKey: string }
  | { what: "Plan"; planKey: string };

export type LiveTopic<W extends Watched = Watched> = Hints[W["what"]];

/** Why a screen should reload: a hint about what it watches, or it (again) started watching after a (re)connect. */
export type LiveReason<W extends Watched = Watched> = { hint: LiveTopic<W> } | { watching: "first" | "again" };

export type LiveCallbacks<W extends Watched> = {
  reload: (why: LiveReason<W>) => void;
  /** Whether hints arrive: true once watching, false while (re)connecting or when the connection is lost. */
  live?: (live: boolean) => void;
};

/** The hub method that joins what is watched, and its arguments. */
function invocation(watched: Watched): [method: string, ...args: string[]] {
  switch (watched.what) {
    case "Table":
      return ["WatchTable", watched.tableKey];
    case "Plan":
      return ["WatchPlan", watched.planKey];
    default:
      return [`Watch${watched.what}`];
  }
}

/** A stable name for what is watched, for a screen to tell whether it changed. */
export const watchedKey = (watched: Watched | null) => (watched === null ? "" : invocation(watched).join(":"));

/**
 * Watches `watched` on the live hub until the returned stop is called: reloads on each hint and each time watching
 * starts, and tells whether it is live. The SignalR client loads only now, so it never weighs on a page's first
 * screen, and nothing touches the browser until this is called. Nothing is told after stop, so a screen can start
 * and stop it as often as it mounts (React's StrictMode mounts twice).
 */
export function watchLive<W extends Watched>(watched: W, { reload, live = () => {} }: LiveCallbacks<W>): () => void {
  let stopped = false;
  let stop = () => {};
  const [method, ...args] = invocation(watched);

  void import("@microsoft/signalr").then(({ HubConnectionBuilder, HubConnectionState }) => {
    if (stopped) {
      return;
    }

    const hub = new HubConnectionBuilder()
      .withUrl(LIVE_HUB_PATH, { headers: deviceTokenHeaders() })
      .withAutomaticReconnect()
      .build();

    const offline = () => !stopped && live(false);

    const watch = async (watching: "first" | "again") => {
      await hub.invoke(method, ...args);
      if (stopped) {
        return;
      }

      live(true);
      reload({ watching });
    };

    hub.on("changed", (hint: { topic: LiveTopic<W> }) => !stopped && reload({ hint: hint.topic }));
    hub.onreconnecting(offline);
    hub.onreconnected(() => void watch("again").catch(offline));
    hub.onclose(offline);

    hub.start().then(() => watch("first")).catch(offline);

    stop = () => {
      if (hub.state !== HubConnectionState.Disconnected) {
        void hub.stop();
      }
    };
  });

  return () => {
    stopped = true;
    stop();
  };
}
