import { useContext, useState, type FormEvent, type ReactNode } from "react";
import type { Outcome } from "@khaidai/api-client";
import { describe, Session } from "./outcomes";

export function Field({ label, children }: { label: string; children: ReactNode }) {
  return (
    <label>
      {label}
      {children}
    </label>
  );
}

export function Problem({ error }: { error: string | null }) {
  return error ? (
    <p className="error" role="alert">
      {error}
    </p>
  ) : null;
}

/**
 * Runs a change: one at a time, then `then` with what it answered, or what went wrong in words meant for people.
 * When the session has ended, it goes back to sign-in.
 */
export function useSubmit() {
  const session = useContext(Session);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const run = async <T,>(
    call: () => Promise<Outcome<T>>,
    then?: (value: T) => void | Promise<void>,
  ): Promise<Outcome<T>> => {
    setBusy(true);
    setError(null);

    try {
      const outcome = await call();

      if (outcome.kind === "ok") {
        await then?.(outcome.value);
      } else if (outcome.kind === "signedOut") {
        session.signedOut();
      } else {
        setError(describe(outcome));
      }

      return outcome;
    } finally {
      setBusy(false);
    }
  };

  /** A form's submission: run, without the browser's own submit. */
  const submit = <T,>(e: FormEvent, call: () => Promise<Outcome<T>>, then?: (value: T) => void | Promise<void>) => {
    e.preventDefault();

    return run(call, then);
  };

  return { error, busy, run, submit };
}
