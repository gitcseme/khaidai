import { useCallback, useMemo, useState, type FormEvent } from "react";
import {
  addAdmin,
  addArea,
  areaLabel,
  changeArea,
  changeSlug,
  getAreas,
  removeArea,
  setOffline,
  type AdminRestaurant,
  type Area,
  adminMenuEditor,
  adminSignIn,
  adminSignOut,
  changeMediaLimits,
  createRestaurant,
  getAdminMe,
  getAdminRestaurants,
  getMediaLimits,
  MOST_PHOTOS_PER_MENU_ITEM,
  type MediaLimits,
} from "@khaidai/api-client";
import { Field, Problem, useSubmit } from "./forms";
import { MenuEditor } from "./MenuEditor";
import { Loaded, Session, useOutcome, useScreenData } from "./outcomes";
import { pathOf, type Route } from "./routes";

/**
 * The back office at /admin, for Khaidai Admin only: signed in with email, password and an authenticator code. It
 * opens on the back office itself or on one Restaurant's Menu.
 */
export function AdminApp({ route }: { route: Extract<Route, { name: "backOffice" | "adminMenu" }> }) {
  const { state: me, reload } = useOutcome(getAdminMe);
  const session = useMemo(() => ({ signedOut: () => void reload() }), [reload]);

  if (me.kind === "signedOut") {
    return (
      <Session.Provider value={session}>
        <AdminSignIn onSignedIn={() => void reload()} />
      </Session.Provider>
    );
  }

  return (
    <Session.Provider value={session}>
      <Loaded state={me} loading="Loading…">
        {(me) => (
          <>
            <header className="who">
              <span>Khaidai Admin · {me.email}</span>
              <nav>
                <a href={pathOf({ name: "backOffice" })} aria-current={route.name === "backOffice" ? "page" : undefined}>
                  Back office
                </a>
              </nav>
              <button type="button" className="link" onClick={() => void adminSignOut().then(reload)}>
                Sign out
              </button>
            </header>

            {route.name === "adminMenu" ? (
              <AdminMenu slug={route.slug} />
            ) : (
              <main className="back-office">
                <Restaurants />
                <Areas />
                <CreateRestaurant />
                <AddAdmin />
              </main>
            )}
          </>
        )}
      </Loaded>
    </Session.Provider>
  );
}

function AdminSignIn({ onSignedIn }: { onSignedIn: () => void }) {
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  const { error, busy, submit } = useSubmit();

  const signIn = async (e: FormEvent) => {
    await submit(e, () => adminSignIn(email, password, code), onSignedIn);
    setCode("");
  };

  return (
    <main className="sign-in">
      <h1>Khaidai Admin</h1>

      <form onSubmit={signIn}>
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

/**
 * Khaidai Admin on one Restaurant: its media limits, and its Menu, edited on its behalf with the Staff app's Menu
 * editor.
 */
function AdminMenu({ slug }: { slug: string }) {
  const api = useMemo(() => adminMenuEditor(slug), [slug]);
  // The editor shows the limits too, so it loads again once they change.
  const [limitsSaved, setLimitsSaved] = useState(0);

  return (
    <>
      <MediaLimitsPanel slug={slug} onSaved={() => setLimitsSaved((n) => n + 1)} />
      <p className="on-behalf">Editing the Menu of {slug} on its behalf. Every change is recorded against you.</p>
      <MenuEditor key={limitsSaved} api={api} />
    </>
  );
}

/**
 * How many photos each of the Restaurant's Menu Items may have, and whether it may have a video; lowering a limit
 * keeps the media already there.
 */
function MediaLimitsPanel({ slug, onSaved }: { slug: string; onSaved: () => void }) {
  const load = useCallback(() => getMediaLimits(slug), [slug]);
  const { state } = useScreenData(load);

  return (
    <section className="panel media-limits">
      <h1>Media limits</h1>
      <Loaded state={state} loading="Loading…">
        {(limits) => <MediaLimitsForm slug={slug} limits={limits} onSaved={onSaved} />}
      </Loaded>
    </section>
  );
}

function MediaLimitsForm({ slug, limits, onSaved }: { slug: string; limits: MediaLimits; onSaved: () => void }) {
  const [photos, setPhotos] = useState(String(limits.maxPhotosPerMenuItem));
  const [video, setVideo] = useState(limits.videoAllowed);
  const [saved, setSaved] = useState(false);
  const { error, busy, submit } = useSubmit();

  const save = (e: FormEvent) =>
    submit(
      e,
      () => changeMediaLimits(slug, { maxPhotosPerMenuItem: Number(photos), videoAllowed: video }),
      () => {
        setSaved(true);
        onSaved();
      },
    );

  return (
    <form onSubmit={save}>
      <Field label="Photos per Menu Item">
        <input
          type="number"
          inputMode="numeric"
          min={0}
          max={MOST_PHOTOS_PER_MENU_ITEM}
          step={1}
          required
          value={photos}
          onChange={(e) => {
            setPhotos(e.target.value);
            setSaved(false);
          }}
        />
      </Field>

      <label className="check">
        <input
          type="checkbox"
          checked={video}
          onChange={(e) => {
            setVideo(e.target.checked);
            setSaved(false);
          }}
        />
        Video allowed, one per Menu Item
      </label>

      <Problem error={error} />

      <button type="submit" disabled={busy}>
        Save media limits
      </button>

      {saved && (
        <p className="done" role="status">
          Saved. Menu Items keep the photos and videos they have.
        </p>
      )}
    </form>
  );
}

/**
 * Every Restaurant: whether Guests can open it, a link to edit its Menu on its behalf, taking it offline and back,
 * and changing its slug, which only Khaidai Admin does.
 */
function Restaurants() {
  const { state, reload } = useScreenData(getAdminRestaurants);

  return (
    <section className="panel">
      <h1>Restaurants</h1>
      <Loaded state={state} loading="Loading…">
        {(restaurants) =>
          restaurants.length === 0 ? (
            <p className="empty">No Restaurants yet.</p>
          ) : (
            <ul className="restaurants">
              {restaurants.map((r) => (
                <AdminRestaurantRow key={r.slug} restaurant={r} onChanged={reload} />
              ))}
            </ul>
          )
        }
      </Loaded>
    </section>
  );
}

function AdminRestaurantRow({ restaurant: r, onChanged }: { restaurant: AdminRestaurant; onChanged: () => Promise<void> }) {
  const [editingSlug, setEditingSlug] = useState(false);
  const [slug, setSlug] = useState(r.slug);
  const { error, busy, run, submit } = useSubmit();
  const state = r.offline ? "Offline" : r.live ? "Live" : "Not live yet";

  const saveSlug = (e: FormEvent) =>
    submit(
      e,
      () => changeSlug(r.slug, slug),
      async () => {
        setEditingSlug(false);
        await onChanged();
      },
    );

  return (
    <li data-testid="admin-restaurant">
      <span>
        {r.name.en} <span lang="bn">{r.name.bn}</span> · {r.slug} <span className="state">{state}</span>
      </span>
      <a href={pathOf({ name: "adminMenu", slug: r.slug })}>Edit Menu</a>
      <button type="button" className="link" disabled={busy} onClick={() => void run(() => setOffline(r.slug, !r.offline), onChanged)}>
        {r.offline ? `Bring ${r.name.en} back online` : `Take ${r.name.en} offline`}
      </button>
      <button type="button" className="link" onClick={() => setEditingSlug(!editingSlug)}>
        Change slug
      </button>
      {editingSlug && (
        <form onSubmit={saveSlug}>
          <p className="hint">The old public link stops working, on every poster and QR card that prints it.</p>
          <Field label={`New slug for ${r.name.en}`}>
            <input
              required
              pattern="[a-z0-9]+(-[a-z0-9]+)*"
              minLength={3}
              maxLength={40}
              value={slug}
              onChange={(e) => setSlug(e.target.value.toLowerCase())}
            />
          </Field>
          <button type="submit" disabled={busy}>
            Save slug
          </button>
        </form>
      )}
      <Problem error={error} />
    </li>
  );
}

/** Khaidai Admin's Area list (city › area): Restaurants pick their Area from it, and Guests filter the finder by it. */
function Areas() {
  const { state, reload } = useScreenData(getAreas);

  return (
    <section className="panel">
      <h1>Areas</h1>
      <Loaded state={state} loading="Loading…">
        {(areas) => (
          <>
            {areas.length === 0 ? (
              <p className="empty">No Areas yet.</p>
            ) : (
              <ul className="areas">
                {areas.map((area) => (
                  <AreaRow key={area.id} area={area} onChanged={reload} />
                ))}
              </ul>
            )}
            <AreaForm onSaved={reload} />
          </>
        )}
      </Loaded>
    </section>
  );
}

function AreaRow({ area, onChanged }: { area: Area; onChanged: () => Promise<void> }) {
  const [editing, setEditing] = useState(false);
  const { error, busy, run } = useSubmit();
  const label = areaLabel(area, "en");

  return (
    <li>
      <span>
        {label} <span lang="bn">{areaLabel(area, "bn")}</span>
      </span>
      <button type="button" className="link" onClick={() => setEditing(!editing)}>
        Correct
      </button>
      <button type="button" className="link danger" disabled={busy} onClick={() => void run(() => removeArea(area.id), onChanged)}>
        Remove {label}
      </button>
      {editing && (
        <AreaForm
          area={area}
          onSaved={async () => {
            setEditing(false);
            await onChanged();
          }}
        />
      )}
      <Problem error={error} />
    </li>
  );
}

/** Adds an Area, or corrects `area`: its city and name, each in English and Bangla. */
function AreaForm({ area, onSaved }: { area?: Area; onSaved: () => Promise<void> }) {
  const [cityEn, setCityEn] = useState(area?.city.en ?? "");
  const [cityBn, setCityBn] = useState(area?.city.bn ?? "");
  const [nameEn, setNameEn] = useState(area?.name.en ?? "");
  const [nameBn, setNameBn] = useState(area?.name.bn ?? "");
  const { error, busy, submit } = useSubmit();

  const save = (e: FormEvent) =>
    submit(
      e,
      () => {
        const draft = { cityEn, cityBn, nameEn, nameBn };

        return area ? changeArea(area.id, draft) : addArea(draft);
      },
      async () => {
        if (!area) {
          setNameEn("");
          setNameBn("");
        }
        await onSaved();
      },
    );

  return (
    <form onSubmit={save}>
      <Field label="City in English">
        <input required maxLength={60} placeholder="Dhaka" value={cityEn} onChange={(e) => setCityEn(e.target.value)} />
      </Field>
      <Field label="City in Bangla">
        <input required lang="bn" maxLength={60} placeholder="ঢাকা" value={cityBn} onChange={(e) => setCityBn(e.target.value)} />
      </Field>
      <Field label="Area in English">
        <input required maxLength={60} placeholder="Dhanmondi" value={nameEn} onChange={(e) => setNameEn(e.target.value)} />
      </Field>
      <Field label="Area in Bangla">
        <input required lang="bn" maxLength={60} placeholder="ধানমন্ডি" value={nameBn} onChange={(e) => setNameBn(e.target.value)} />
      </Field>
      <Problem error={error} />
      <button type="submit" disabled={busy}>
        {area ? "Save Area" : "Add Area"}
      </button>
    </form>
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
  const { error, busy, submit } = useSubmit();

  const create = (e: FormEvent) =>
    submit(
      e,
      () => createRestaurant({ nameEn, nameBn, slug, owner: { name: ownerName, phone: ownerPhone } }),
      (result) => {
        setCreated({ slug: result.slug, ownerPhone });
        setNameEn("");
        setNameBn("");
        setSlug("");
        setOwnerName("");
        setOwnerPhone("");
      },
    );

  return (
    <section className="panel">
      <h1>Create a Restaurant</h1>

      <form onSubmit={create}>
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
  const { error, busy, submit } = useSubmit();

  const add = (e: FormEvent) =>
    submit(
      e,
      () => addAdmin(email),
      ({ setupToken }) => {
        setLink(location.origin + pathOf({ name: "adminSetup", setupToken }));
        setEmail("");
      },
    );

  return (
    <section className="panel">
      <h1>Add a Khaidai Admin</h1>

      <form onSubmit={add}>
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
