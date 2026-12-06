import { useEffect, useState, type FormEvent } from "react";
import QRCode from "qrcode";
import { finishAdminSetup, getAdminSetup, type AdminSetup as Setup } from "@khaidai/api-client";
import { CodeInput } from "./Admin";
import { Field, Problem, useSubmit } from "./forms";

const MINIMUM_PASSWORD_LENGTH = 12;

/**
 * Where a setup link lands (/admin/setup/<token>): a new Khaidai Admin chooses a password and sets up
 * their authenticator app, then is signed in. The link works once, within 24 hours.
 */
export function AdminSetup({ setupToken, onSignedIn }: { setupToken: string; onSignedIn: () => void }) {
  // undefined: still finding out; null: the link has been used or has run out.
  const [setup, setSetup] = useState<Setup | null | undefined>(undefined);
  const [qr, setQr] = useState<string | null>(null);
  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  const { error, busy, run } = useSubmit();

  useEffect(() => {
    getAdminSetup(setupToken).then(setSetup, () => setSetup(null));
  }, [setupToken]);

  useEffect(() => {
    if (setup) {
      void QRCode.toDataURL(setup.totpUri, { margin: 1, width: 220 }).then(setQr);
    }
  }, [setup]);

  if (setup === undefined) {
    return <p className="empty">Loading…</p>;
  }

  if (setup === null) {
    return (
      <main className="sign-in">
        <h1>Set up Khaidai Admin</h1>
        <p className="error">This setup link has been used or has run out. Ask another Khaidai Admin for a new one.</p>
      </main>
    );
  }

  const submit = (e: FormEvent) =>
    run(e, async () => {
      try {
        await finishAdminSetup(setupToken, password, code);
        onSignedIn();
      } finally {
        setCode("");
      }
    });

  return (
    <main className="sign-in">
      <h1>Set up Khaidai Admin</h1>
      <p>For {setup.email}.</p>

      <form onSubmit={submit}>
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
    </main>
  );
}
