import { useCallback, useState, type ChangeEvent } from "react";
import {
  areaLabel,
  changeProfile,
  COVER_MIN,
  getAreas,
  getProfile,
  LOGO_MIN,
  removeProfilePhoto,
  setListedInFinder,
  setLive,
  uploadProfilePhoto,
  type Area,
  type Outcome,
  type ProfilePhotoKind,
  type RestaurantProfile,
} from "@khaidai/api-client";
import { Field, Problem, useSubmit } from "./forms";
import { Loaded, useScreenData } from "./outcomes";
import { COVER_PHOTO, LOGO_PHOTO, photoForUpload, type PhotoShape } from "./photoUpload";

/**
 * The Restaurant's profile and Go live, on the Settings screen for Managers and Owners: what Guests read on its
 * public page, and whether its QR codes and public link are open to them yet.
 */
export function ProfileSettings() {
  const load = useCallback(async (): Promise<Outcome<{ profile: RestaurantProfile; areas: Area[] }>> => {
    const [profile, areas] = await Promise.all([getProfile(), getAreas()]);
    if (profile.kind !== "ok") {
      return profile;
    }

    return areas.kind === "ok" ? { kind: "ok", value: { profile: profile.value, areas: areas.value } } : areas;
  }, []);
  const { state, reload } = useScreenData(load);

  return (
    <Loaded state={state} loading="Loading the profile…">
      {({ profile, areas }) => (
        <>
          <GoLive profile={profile} onChanged={reload} />
          <h2>Profile</h2>
          <ProfileForm profile={profile} areas={areas} onSaved={reload} />
          <ProfilePhoto
            which="logo"
            label="Logo"
            url={profile.logoUrl}
            shape={LOGO_PHOTO}
            hint={`Square, at least ${LOGO_MIN.width} × ${LOGO_MIN.height} pixels`}
            onChanged={reload}
          />
          <ProfilePhoto
            which="cover"
            label="Cover photo"
            url={profile.coverUrl}
            shape={COVER_PHOTO}
            hint={`Wide, at least ${COVER_MIN.width} × ${COVER_MIN.height} pixels: also what link previews show`}
            onChanged={reload}
          />
        </>
      )}
    </Loaded>
  );
}

/**
 * Go live opens the Restaurant's QR codes and public link to Guests; before it they say "Opening soon". While Khaidai
 * Admin has taken the Restaurant offline, they say so whatever Go live is. Once live, Guests find it in the finder
 * too, unless an Owner or Manager takes it out.
 */
function GoLive({ profile, onChanged }: { profile: RestaurantProfile; onChanged: () => Promise<void> }) {
  const { error, busy, run } = useSubmit();

  return (
    <section className="panel go-live">
      <h2>Go live</h2>
      {profile.offline ? (
        <p role="status">Khaidai has taken the Restaurant offline: Guests see "Opening soon". Contact Khaidai.</p>
      ) : (
        <p role="status">
          {profile.live
            ? "Live: Guests open the Menu from the QR codes and the public link."
            : 'Not live yet: the QR codes and the public link say "Opening soon".'}
        </p>
      )}
      <p className="hint">
        Public link: <a href={profile.publicUrl}>{profile.publicUrl}</a>
      </p>
      <Problem error={error} />
      <button type="button" disabled={busy} onClick={() => void run(() => setLive(!profile.live), onChanged)}>
        {profile.live ? "Stop taking Guests" : "Go live"}
      </button>
      <label className="check">
        <input
          type="checkbox"
          checked={profile.listedInFinder}
          disabled={busy}
          onChange={(e) => void run(() => setListedInFinder(e.target.checked), onChanged)}
        />
        Listed in the finder
      </label>
      <p className="hint">
        {profile.listedInFinder
          ? "In the finder: once live, Guests find it there by its name and Area."
          : "Not in the finder: Guests open it only from its QR codes and public link."}
      </p>
    </section>
  );
}

function ProfileForm({
  profile,
  areas,
  onSaved,
}: {
  profile: RestaurantProfile;
  areas: Area[];
  onSaved: () => Promise<void>;
}) {
  const [nameEn, setNameEn] = useState(profile.name.en ?? "");
  const [nameBn, setNameBn] = useState(profile.name.bn ?? "");
  const [areaId, setAreaId] = useState(profile.areaId ?? "");
  const [address, setAddress] = useState(profile.address ?? "");
  const [phone, setPhone] = useState(profile.phone ?? "");
  const [hours, setHours] = useState(profile.openingHours ?? "");
  const [saved, setSaved] = useState(false);
  const { error, busy, submit } = useSubmit();

  return (
    <form
      className="panel"
      onSubmit={(e) =>
        void submit(
          e,
          () => {
            setSaved(false);

            return changeProfile({
              nameEn,
              nameBn,
              areaId: areaId || null,
              address: address.trim() || null,
              phone: phone.trim() || null,
              openingHours: hours.trim() || null,
            });
          },
          async () => {
            setSaved(true);
            await onSaved();
          },
        )
      }
    >
      <Field label="Name in English">
        <input required maxLength={100} value={nameEn} onChange={(e) => setNameEn(e.target.value)} />
      </Field>
      <Field label="Name in Bangla">
        <input required lang="bn" maxLength={100} value={nameBn} onChange={(e) => setNameBn(e.target.value)} />
      </Field>
      <Field label="Area">
        <select value={areaId} onChange={(e) => setAreaId(e.target.value)}>
          <option value="">Not set</option>
          {areas.map((area) => (
            <option key={area.id} value={area.id}>
              {areaLabel(area, "en")}
            </option>
          ))}
        </select>
      </Field>
      <Field label="Address">
        <input maxLength={200} value={address} onChange={(e) => setAddress(e.target.value)} />
      </Field>
      <Field label="Phone number Guests call">
        <input type="tel" maxLength={20} value={phone} onChange={(e) => setPhone(e.target.value)} />
      </Field>
      <Field label="Opening hours">
        <textarea
          rows={2}
          maxLength={300}
          placeholder="Every day 11:00–23:00"
          value={hours}
          onChange={(e) => setHours(e.target.value)}
        />
      </Field>
      <Problem error={error} />
      {saved && (
        <p className="done" role="status">
          Profile saved
        </p>
      )}
      <button type="submit" disabled={busy}>
        Save profile
      </button>
    </form>
  );
}

/** The logo or cover photo: chosen from the phone's camera or gallery, cropped to its shape in the browser. */
function ProfilePhoto({
  which,
  label,
  url,
  shape,
  hint,
  onChanged,
}: {
  which: ProfilePhotoKind;
  label: string;
  url: string | null;
  shape: PhotoShape;
  hint: string;
  onChanged: () => Promise<void>;
}) {
  const [unreadable, setUnreadable] = useState(false);
  const { error, busy, run } = useSubmit();

  const upload = async (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = "";
    setUnreadable(false);
    if (!file) {
      return;
    }

    const photo = await photoForUpload(file, shape);
    if (!photo) {
      setUnreadable(true);
      return;
    }

    await run(() => uploadProfilePhoto(which, photo), onChanged);
  };

  return (
    <fieldset className={`panel profile-photo ${which}`}>
      <legend>
        {label} <small>{hint}</small>
      </legend>
      {url && <img src={url} alt={label} />}
      <label className="add-photo">
        {url ? `Change the ${label.toLowerCase()}` : `Add a ${label.toLowerCase()}`}
        <input type="file" accept="image/*" disabled={busy} onChange={(e) => void upload(e)} />
      </label>
      {url && (
        <button type="button" className="link" disabled={busy} onClick={() => void run(() => removeProfilePhoto(which), onChanged)}>
          Remove the {label.toLowerCase()}
        </button>
      )}
      {unreadable && (
        <p className="error" role="alert">
          That file isn't a photo the browser can read.
        </p>
      )}
      <Problem error={error} />
    </fieldset>
  );
}
