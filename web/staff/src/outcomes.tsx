import { createContext, useCallback, useContext, useEffect, useRef, useState, type ReactNode } from "react";
import type { Failure, Outcome } from "@khaidai/api-client";

/**
 * What the Staff app makes of a request's outcome, in one place: the words for each failure, loading a screen's
 * data (retrying while Khaidai can't be reached), and going back to sign-in when the session has ended.
 */

export const UNREACHABLE = "Couldn't reach Khaidai. Check the connection and try again.";

export const NOT_ALLOWED = "Your Roles don't open this.";

const RETRY_MS = 3000;

/** What to do when a request finds nobody signed in any more: show sign-in again. */
export const Session = createContext<{ signedOut: () => void }>({ signedOut: () => location.reload() });

/** A failure in words meant for the person using the app. */
export function describe(failure: Failure): string {
  switch (failure.kind) {
    case "signedOut":
      return "You've been signed out. Sign in again.";
    case "forbidden":
      return failure.message ?? NOT_ALLOWED;
    case "notFound":
      return failure.message ?? "That isn't there any more. Reload and try again.";
    case "rejected":
      return failure.message;
    case "unreachable":
      return UNREACHABLE;
  }
}

/** A screen's data: still loading, or what came of the last request for it. */
export type Loadable<T> = { kind: "loading" } | Outcome<T>;

/**
 * Loads with `load` (which must be stable, e.g. from useCallback) and again on `reload()`. While Khaidai can't be
 * reached it retries every few seconds and keeps showing what it loaded last; an answer to an older request than
 * the latest is ignored.
 */
export function useOutcome<T>(load: () => Promise<Outcome<T>>) {
  const [state, setState] = useState<Loadable<T>>({ kind: "loading" });
  const latest = useRef(0);
  const retry = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);

  const reload = useCallback(
    async function loadNow() {
      const request = ++latest.current;
      clearTimeout(retry.current);

      const outcome = await load();
      if (request !== latest.current) {
        return;
      }

      if (outcome.kind === "unreachable") {
        retry.current = setTimeout(() => void loadNow(), RETRY_MS);
        setState((last) => (last.kind === "ok" ? last : outcome));
      } else {
        setState(outcome);
      }
    },
    [load],
  );

  useEffect(() => {
    void reload();

    return () => {
      latest.current++;
      clearTimeout(retry.current);
    };
  }, [reload]);

  return { state, reload };
}

/** useOutcome for a screen behind sign-in: when the session has ended, it goes back to sign-in. */
export function useScreenData<T>(load: () => Promise<Outcome<T>>) {
  const session = useContext(Session);
  const loaded = useOutcome(load);

  const signedOut = loaded.state.kind === "signedOut";
  useEffect(() => {
    if (signedOut) {
      session.signedOut();
    }
  }, [signedOut, session]);

  return loaded;
}

/** Shows `children` with the loaded value, or in words what is happening instead. */
export function Loaded<T>({
  state,
  loading,
  notFound,
  children,
}: {
  state: Loadable<T>;
  loading: string;
  /** What a notFound means on this screen, when the API doesn't say. */
  notFound?: string;
  children: (value: T) => ReactNode;
}) {
  switch (state.kind) {
    case "ok":
      return children(state.value);
    case "loading":
    case "signedOut":
      return <p className="empty">{loading}</p>;
    case "notFound":
      return <p className="empty">{state.message ?? notFound ?? describe(state)}</p>;
    default:
      return <p className="empty">{describe(state)}</p>;
  }
}
