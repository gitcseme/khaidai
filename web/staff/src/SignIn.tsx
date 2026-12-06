import { useState, type FormEvent } from "react";
import { ApiError, choosePin, signIn } from "@khaidai/api-client";

/**
 * Staff sign in with their phone number and 4-digit PIN from any device. New Staff (and Staff whose
 * PIN was cleared) choose their own PIN instead, within 24 hours; choosing it also signs them in.
 */
export function SignIn({ onSignedIn }: { onSignedIn: () => void }) {
  const [choosing, setChoosing] = useState(false);
  const [phone, setPhone] = useState("");
  const [pin, setPin] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setError(null);

    try {
      await (choosing ? choosePin : signIn)(phone, pin);
      onSignedIn();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "Couldn't reach Khaidai. Check the connection and try again.");
      setPin("");
    } finally {
      setBusy(false);
    }
  };

  return (
    <main className="sign-in">
      <h1>{choosing ? "Choose your PIN" : "Staff sign in"}</h1>

      <form onSubmit={submit}>
        <label>
          Phone number
          <input
            type="tel"
            autoComplete="tel"
            required
            value={phone}
            onChange={(e) => setPhone(e.target.value)}
          />
        </label>

        <label>
          {choosing ? "New 4-digit PIN" : "PIN"}
          <input
            type="password"
            inputMode="numeric"
            autoComplete={choosing ? "new-password" : "current-password"}
            pattern="[0-9]{4}"
            maxLength={4}
            required
            value={pin}
            onChange={(e) => setPin(e.target.value.replace(/\D/g, ""))}
          />
        </label>

        {error && (
          <p className="error" role="alert">
            {error}
          </p>
        )}

        <button type="submit" disabled={busy}>
          {choosing ? "Save PIN and sign in" : "Sign in"}
        </button>
      </form>

      <button
        type="button"
        className="link"
        onClick={() => {
          setChoosing(!choosing);
          setError(null);
        }}
      >
        {choosing ? "I already have a PIN" : "New here? Choose your PIN"}
      </button>
    </main>
  );
}
