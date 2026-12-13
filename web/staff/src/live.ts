import { useEffect, useRef, useState } from "react";
import { watchedKey, watchLive, type LiveReason, type Watched } from "@khaidai/api-client";

/**
 * Keeps a screen live while it shows: watches `watched` (nothing while null) and calls `reload` on every hint and
 * each time watching starts, after every reconnect too. Tells whether hints arrive, for the screen's Offline banner.
 */
export function useLive<W extends Watched>(watched: W | null, reload: (why: LiveReason<W>) => void): boolean {
  const [live, setLive] = useState(false);
  const latestReload = useRef(reload);
  const key = watchedKey(watched);

  useEffect(() => {
    latestReload.current = reload;
  });

  useEffect(() => {
    if (watched === null) {
      return;
    }

    const stop = watchLive(watched, { reload: (why) => latestReload.current(why), live: setLive });

    return () => {
      stop();
      setLive(false);
    };
    // What is watched is known by its key: a new object for the same thing keeps the connection.
  }, [key]);

  return live;
}
