import { useCallback, useEffect, useState, type FormEvent, type ReactNode } from "react";
import {
  addAdmin,
  adminSignIn,
  adminSignOut,
  ApiError,
  createRestaurant,
  getAdminMe,
  type AdminMe,
} from "@khaidai/api-client";

const RETRY_MS = 3000;

/** The back office at /admin, for Khaidai Admin only: signed in with email, password and an authenticator code. */
export function AdminApp() {
  // undefined: still finding out; null: no Khaidai Admin signed in on this device.
  const [me, setMe] = useState<AdminMe | null | undefined>(undefined);

  const load = useCallback(function loadMe() {
    getAdminMe()
      .then(setMe)
      .catch(() => setTimeout(loadMe, RETRY_MS));
  }, []);

  useEffect(load, [load]);

  if (me === undefined) {
    return <p className="empty">Loading…</p>;
  }

  if (me === null) {
    return <AdminSignIn onSignedIn={load} />;
  }

  return (
    <>
      <header className="who">
        <span>Khaidai Admin · {me.email}</span>
        <button type="button" className="link" onClick={() => void adminSignOut().finally(load)}>
          Sign out
        </button>
      </header>

      <main className="back-office">
        <CreateRestaurant />
        <AddAdmin />
      </main>
    </>
  );
}

function AdminSignIn({ onSignedIn }: { onSignedIn: () => void }) {
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  const { error, busy, run } = useSubmit();

  const submit = (e: FormEvent) =>
    run(e, async () => {
      try {
        await adminSignIn(email, password, code);
        onSignedIn();
      } finally {
        setCode("");
      }
    });

  return (
    <main className="sign-in">
      <h1>Khaidai Admin</h1>

      <form onSubmit={submit}>
        <Field label="Email">
          <input type="email" autoComplete="username" required value={email} onChange={(e) => setEmail(e.target.value)} />
        </Field>

        <Field label="Password">
          <input
            type="password"
            autoComplete="current-password"
            required
            value={password}
            onChange={(e) => setPassword(e.target.value)}
          />
        </Field>

        <Field label="Code from your authenticator app">
          <CodeInput value={code} onChange={setCode} />
        </Field>

        <Problem error={error} />

        <button type="submit" disabled={busy}>
          Sign in
        </button>
      </form>
    </main>
  );
}

/** A Restaurant and its first Owner, who then has 24 hours to choose a PIN in the Staff app. */
function CreateRestaurant() {
  const [nameEn, setNameEn] = useState("");
  const [nameBn, setNameBn] = useState("");
  const [slug, setSlug] = useState("");
  const [ownerName, setOwnerName] = useState("");
  const [ownerPhone, setOwnerPhone] = useState("");
  const [created, setCreated] = useState<{ slug: string; ownerPhone: string } | null>(null);
  const { error, busy, run } = useSubmit();

  const submit = (e: FormEvent) =>
    run(e, async () => {
      const result = await createRestaurant({ nameEn, nameBn, slug, owner: { name: ownerName, phone: ownerPhone } });
      setCreated({ slug: result.slug, ownerPhone });
      setNameEn("");
      setNameBn("");
      setSlug("");
      setOwnerName("");
      setOwnerPhone("");
    });

  return (
    <section className="panel">
      <h1>Create a Restaurant</h1>

      <form onSubmit={submit}>
        <Field label="Name in English">
          <input required value={nameEn} onChange={(e) => setNameEn(e.target.value)} />
        </Field>

        <Field label="Name in Bangla">
          <input required lang="bn" value={nameBn} onChange={(e) => setNameBn(e.target.value)} />
        </Field>

        <Field label="Slug (in khaidai.app/r/…)">
          <input
            required
            pattern="[a-z0-9]+(-[a-z0-9]+)*"
            minLength={3}
            maxLength={40}
            placeholder="star-kabab"
            value={slug}
            onChange={(e) => setSlug(e.target.value.toLowerCase())}
          />
        </Field>

        <Field label="Owner's name">
          <input required value={ownerName} onChange={(e) => setOwnerName(e.target.value)} />
        </Field>

        <Field label="Owner's mobile number">
          <input type="tel" required value={ownerPhone} onChange={(e) => setOwnerPhone(e.target.value)} />
        </Field>

        <Problem error={error} />

        <button type="submit" disabled={busy}>
          Create Restaurant
        </button>
      </form>

      {created && (
        <p className="done" role="status">
          Created {created.slug}. The Owner chooses a PIN in the Staff app within 24 hours, with phone number{" "}
          {created.ownerPhone}.
        </p>
      )}
    </section>
  );
}

/** Adds a Khaidai Admin and shows the one-time setup link to hand over privately. */
function AddAdmin() {
  const [email, setEmail] = useState("");
  const [link, setLink] = useState<string | null>(null);
  const { error, busy, run } = useSubmit();

  const submit = (e: FormEvent) =>
    run(e, async () => {
      const { setupToken } = await addAdmin(email);
      setLink(`${location.origin}/admin/setup/${setupToken}`);
      setEmail("");
    });

  return (
    <section className="panel">
      <h1>Add a Khaidai Admin</h1>

      <form onSubmit={submit}>
        <Field label="Their email">
          <input type="email" required value={email} onChange={(e) => setEmail(e.target.value)} />
        </Field>

        <Problem error={error} />

        <button type="submit" disabled={busy}>
          Add Khaidai Admin
        </button>
      </form>

      {link && (
        <div className="done" role="status">
          <p>Give this setup link to the new Khaidai Admin privately. It works once, within 24 hours:</p>
          <input readOnly className="setup-link" value={link} onFocus={(e) => e.target.select()} />
        </div>
      )}
    </section>
  );
}

export function Field({ label, children }: { label: string; children: ReactNode }) {
  return (
    <label>
      {label}
      {children}
    </label>
  );
}

export function CodeInput({ value, onChange }: { value: string; onChange: (code: string) => void }) {
  return (
    <input
      inputMode="numeric"
      autoComplete="one-time-code"
      pattern="[0-9]{6}"
      maxLength={6}
      required
      value={value}
      onChange={(e) => onChange(e.target.value.replace(/\D/g, ""))}
    />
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
