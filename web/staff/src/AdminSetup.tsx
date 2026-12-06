import { useCallback, useEffect, useState, type FormEvent } from "react";
import QRCode from "qrcode";
import { finishAdminSetup, getAdminSetup, type AdminSetup as Setup } from "@khaidai/api-client";
import { CodeInput } from "./Admin";
import { Field, Problem, useSubmit } from "./forms";
import { Loaded, useOutcome } from "./outcomes";

const MINIMUM_PASSWORD_LENGTH = 12;

/**
 * Where a setup link lands (/admin/setup/<token>): a new Khaidai Admin chooses a password and sets up
 * their authenticator app, then is signed in. The link works once, within 24 hours.
 */
export function AdminSetup({ setupToken, onSignedIn }: { setupToken: string; onSignedIn: () => void }) {
  const load = useCallback(() => getAdminSetup(setupToken), [setupToken]);
  const { state } = useOutcome(load);

  return (
    <main className="sign-in">
      <h1>Set up Khaidai Admin</h1>

      {/* A link that has been used or has run out is notFound, and the API says so in words for the new Khaidai Admin. */}
      <Loaded state={state} loading="Loading…">
        {(setup) => <SetupForm setupToken={setupToken} setup={setup} onSignedIn={onSignedIn} />}
      </Loaded>
    </main>
  );
}

function SetupForm({ setupToken, setup, onSignedIn }: { setupToken: string; setup: Setup; onSignedIn: () => void }) {
  const [qr, setQr] = useState<string | null>(null);
  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  const { error, busy, submit } = useSubmit();

  useEffect(() => {
    void QRCode.toDataURL(setup.totpUri, { margin: 1, width: 220 }).then(setQr);
  }, [setup]);

  const finish = async (e: FormEvent) => {
    await submit(e, () => finishAdminSetup(setupToken, password, code), onSignedIn);
    setCode("");
  };

  return (
    <>
      <p>For {setup.email}.</p>

      <form onSubmit={finish}>
        <Field label={`Choose a password (at least ${MINIMUM_PASSWORD_LENGTH} characters)`}>
          <input
            type="password"
            autoComplete="new-password"
            minLength={MINIMUM_PASSWORD_LENGTH}
            required
            value={password}
            onChange={(e) => setPassword(e.target.value)}
          />
        </Field>

        <div className="qr">
          <p>Scan this with your authenticator app (such as Google Authenticator), or enter the key:</p>
          {qr && <img src={qr} alt="QR code for your authenticator app" width={220} height={220} />}
          <code>{new URL(setup.totpUri).searchParams.get("secret")}</code>
        </div>

        <Field label="Code from your authenticator app">
          <CodeInput value={code} onChange={setCode} />
        </Field>

        <Problem error={error} />

        <button type="submit" disabled={busy}>
          Finish setup and sign in
        </button>
      </form>
    </>
  );
}
