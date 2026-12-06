import { useState, type FormEvent } from "react";
import { choosePin, signIn } from "@khaidai/api-client";
import { Problem, useSubmit } from "./forms";

/**
 * Staff sign in with their phone number and 4-digit PIN from any device. New Staff (and Staff whose
 * PIN was cleared) choose their own PIN instead, within 24 hours; choosing it also signs them in.
 */
export function SignIn({ onSignedIn }: { onSignedIn: () => void }) {
  const [choosing, setChoosing] = useState(false);
  const [phone, setPhone] = useState("");
  const [pin, setPin] = useState("");
  const { error, busy, submit } = useSubmit();
  // The error of the other form (sign in, or choose a PIN) isn't shown after switching.
  const [shown, setShown] = useState(true);

  const signInOrChoose = async (e: FormEvent) => {
    setShown(true);
    const outcome = await submit(e, () => (choosing ? choosePin : signIn)(phone, pin), onSignedIn);

    if (outcome.kind !== "ok") {
      setPin("");
    }
  };

  return (
    <main className="sign-in">
      <h1>{choosing ? "Choose your PIN" : "Staff sign in"}</h1>

      <form onSubmit={signInOrChoose}>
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

        <Problem error={shown ? error : null} />

        <button type="submit" disabled={busy}>
          {choosing ? "Save PIN and sign in" : "Sign in"}
        </button>
      </form>

      <button
        type="button"
        className="link"
        onClick={() => {
          setChoosing(!choosing);
          setShown(false);
        }}
      >
        {choosing ? "I already have a PIN" : "New here? Choose your PIN"}
      </button>
    </main>
  );
}
