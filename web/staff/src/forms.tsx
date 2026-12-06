import { useState, type FormEvent, type ReactNode } from "react";
import { ApiError } from "@khaidai/api-client";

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

/** Runs a form's submission: one at a time, showing what went wrong in words meant for people. */
export function useSubmit() {
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const run = async (e: FormEvent, action: () => Promise<void>) => {
    e.preventDefault();
    setBusy(true);
    setError(null);

    try {
      await action();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "Couldn't reach Khaidai. Check the connection and try again.");
    } finally {
      setBusy(false);
    }
  };

  return { error, busy, run };
}
