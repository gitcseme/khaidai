import { useCallback, useEffect, useRef, useState, type ChangeEvent, type FormEvent, type ReactNode, type RefObject } from "react";
import {
  CATEGORY_COLOURS,
  formatTaka,
  inLanguage,
  MAX_SPICE_LEVEL,
  MENU_TAGS,
  MOST_VIDEO_SECONDS,
  spiceLabel,
  tagLabel,
  poishaFromTaka,
  takaFromPoisha,
  type Bilingual,
  type CategoryDraft,
  type EditorCategory,
  type EditorItem,
  type EditorMenu,
  type EditorOptionGroup,
  type Language,
  type MenuEdit,
  type MenuEditorApi,
  type MenuItemDraft,
  type Outcome,
  type ServingHours,
} from "@khaidai/api-client";
import { Field, Problem, useSubmit } from "./forms";
import { Loaded, useScreenData } from "./outcomes";
import { photoForUpload } from "./photoUpload";
import { trimmedVideo, typedVideo, videoLength } from "./videoUpload";
import { Sortable } from "./Sortable";

const EMPTY: Bilingual = { en: null, bn: null };

/** What Khaidai Admin lets the Restaurant give each Menu Item: how many photos, and whether a video. */
type Media = { mostPhotos: number; videoAllowed: boolean };

const display = (text: Bilingual) => inLanguage(text, "en");

const servedLabel = (hours: ServingHours | null) => (hours ? `Served ${hours.from}–${hours.until}` : null);

const time = (iso: string) => new Date(iso).toLocaleString([], { dateStyle: "medium", timeStyle: "short" });

/**
 * The Menu editor: Categories and Menu Items in Bangla and English, ordered by dragging. Managers and Owners use
 * it in the Staff app at /menu; Khaidai Admin uses the same editor for any Restaurant from the back office.
 * Every change is recorded against whoever made it, and Guests see it at once.
 */
export function MenuEditor({ api }: { api: MenuEditorApi }) {
  const load = useCallback(async (): Promise<Outcome<{ menu: EditorMenu; edits: MenuEdit[] }>> => {
    const [menu, edits] = await Promise.all([api.getMenu(), api.getEdits()]);
    if (menu.kind !== "ok") {
      return menu;
    }

    if (edits.kind !== "ok") {
      return edits;
    }

    return { kind: "ok", value: { menu: menu.value, edits: edits.value } };
  }, [api]);

  const { state, reload } = useScreenData(load);

  return (
    <Loaded state={state} loading="Loading the Menu…" notFound="No Restaurant has this Menu. Check the link.">
      {({ menu, edits }) => <Editor api={api} menu={menu} edits={edits} onChanged={reload} />}
    </Loaded>
  );
}

function Editor({
  api,
  menu,
  edits,
  onChanged,
}: {
  api: MenuEditorApi;
  menu: EditorMenu;
  edits: MenuEdit[];
  onChanged: () => Promise<void>;
}) {
  const { error, run } = useSubmit();

  /** Saves a change made straight from the list (a new order, the language), then shows the Menu as saved. */
  const save = (change: () => Promise<Outcome<unknown>>) => void run(change).then(onChanged);

  return (
    <main className="menu-editor">
      <h1>Menu</h1>

      <DefaultLanguage
        language={menu.defaultLanguage}
        onChange={(language) => save(() => api.setDefaultLanguage(language))}
      />

      <AddCategory api={api} onAdded={onChanged} />

      <Problem error={error} />

      <Sortable
        items={menu.categories}
        label={(c) => display(c.name)}
        onReorder={(ids) => save(() => api.orderCategories(ids))}
        className="categories"
      >
        {(category, handle) => (
          <CategoryPanel
            api={api}
            category={category}
            categories={menu.categories}
            media={{ mostPhotos: menu.maxPhotosPerMenuItem, videoAllowed: menu.videoAllowed }}
            handle={handle}
            onChanged={onChanged}
            onReorder={(ids) => save(() => api.orderItems(category.id, ids))}
          />
        )}
      </Sortable>

      <details className="panel history">
        <summary>Changes ({edits.length})</summary>
        <ul>
          {edits.map((edit, i) => (
            <li key={i}>
              <span>{time(edit.at)}</span> · <strong>{edit.what}</strong> · {edit.by}
              {edit.editor === "KhaidaiAdmin" && " (Khaidai Admin)"}
            </li>
          ))}
        </ul>
      </details>
    </main>
  );
}

function DefaultLanguage({ language, onChange }: { language: Language; onChange: (language: Language) => void }) {
  return (
    <fieldset className="panel choice">
      <legend>Guests first see the Menu in</legend>
      {(["bn", "en"] as const).map((option) => (
        <label key={option}>
          <input type="radio" name="default-language" checked={language === option} onChange={() => onChange(option)} />
          {option === "bn" ? "Bangla" : "English"}
        </label>
      ))}
    </fieldset>
  );
}

const NEW_CATEGORY: CategoryDraft = { name: EMPTY, servingHours: null, colour: null };

function AddCategory({ api, onAdded }: { api: MenuEditorApi; onAdded: () => Promise<void> }) {
  const [category, setCategory] = useState<CategoryDraft>(NEW_CATEGORY);
  const { error, busy, submit } = useSubmit();

  const add = (e: FormEvent) =>
    submit(
      e,
      () => api.addCategory(category),
      async () => {
        setCategory(NEW_CATEGORY);
        await onAdded();
      },
    );

  return (
    <section className="panel">
      <h2>Add a Category</h2>
      <form onSubmit={add} className="inline">
        <CategoryFields value={category} onChange={setCategory} />
        <Problem error={error} />
        <button type="submit" disabled={busy || (!category.name.en?.trim() && !category.name.bn?.trim())}>
          Add Category
        </button>
      </form>
    </section>
  );
}

/**
 * A Category's name, and its Serving Hours in Bangladesh time: both times, or neither for all day. The end may be
 * past midnight, such as 22:00 to 02:00.
 */
function CategoryFields({ value, onChange }: { value: CategoryDraft; onChange: (value: CategoryDraft) => void }) {
  const hours = value.servingHours;
  const setHours = (patch: Partial<ServingHours>) => {
    const next = { from: hours?.from ?? "", until: hours?.until ?? "", ...patch };
    onChange({ ...value, servingHours: next.from || next.until ? next : null });
  };

  return (
    <>
      <BilingualInputs label="Category name" value={value.name} onChange={(name) => onChange({ ...value, name })} />
      <div className="pair">
        <Field label="Served from (optional)">
          <input type="time" value={hours?.from ?? ""} onChange={(e) => setHours({ from: e.target.value })} />
        </Field>
        <Field label="Served until">
          <input
            type="time"
            value={hours?.until ?? ""}
            required={!!hours}
            onChange={(e) => setHours({ until: e.target.value })}
          />
        </Field>
      </div>
      <fieldset className="choice colours">
        <legend>Colour, behind the initials of a Menu Item with no photo</legend>
        {CATEGORY_COLOURS.map((colour, i) => (
          <label key={colour} className="swatch" style={{ background: colour }}>
            <input
              type="radio"
              name="category-colour"
              aria-label={`Colour ${i + 1}`}
              checked={value.colour === colour}
              onChange={() => onChange({ ...value, colour })}
            />
          </label>
        ))}
        {value.colour === null && <small>Left as it is, a new Category gets the next colour.</small>}
      </fieldset>
    </>
  );
}

function CategoryPanel({
  api,
  category,
  categories,
  media,
  handle,
  onChanged,
  onReorder,
}: {
  api: MenuEditorApi;
  category: EditorCategory;
  categories: EditorCategory[];
  media: Media;
  handle: ReactNode;
  onChanged: () => Promise<void>;
  onReorder: (ids: string[]) => void;
}) {
  const [changing, setChanging] = useState(false);
  const [draft, setDraft] = useState<CategoryDraft>(category);
  const [adding, setAdding] = useState(false);
  const { error, busy, submit } = useSubmit();

  const change = (e: FormEvent) =>
    submit(
      e,
      () => api.updateCategory(category.id, { name: draft.name, servingHours: draft.servingHours, colour: draft.colour }),
      async () => {
        setChanging(false);
        await onChanged();
      },
    );

  return (
    <section className="panel category" data-testid="category">
      <div className="head">
        {handle}
        <span className="swatch" style={{ background: category.colour }} aria-hidden="true" />
        <h2>
          {category.name.en ?? "—"} <span lang="bn">{category.name.bn ?? "—"}</span>
          {servedLabel(category.servingHours) && <small className="served"> · {servedLabel(category.servingHours)}</small>}
        </h2>
        <button
          type="button"
          className="link"
          onClick={() => {
            setDraft(category);
            setChanging(!changing);
          }}
        >
          Edit Category
        </button>
      </div>

      {changing && (
        <form onSubmit={change} className="inline">
          <CategoryFields value={draft} onChange={setDraft} />
          <Problem error={error} />
          <button type="submit" disabled={busy}>
            Save Category
          </button>
        </form>
      )}

      <Sortable items={category.items} label={(i) => display(i.name)} onReorder={onReorder} className="items">
        {(item, itemHandle) => (
          <ItemRow
            api={api}
            item={item}
            categories={categories}
            media={media}
            handle={itemHandle}
            onChanged={onChanged}
          />
        )}
      </Sortable>

      {adding ? (
        <ItemForm
          categories={categories}
          initial={newItem(category.id)}
          submitLabel="Add Menu Item"
          onSave={(draft) => api.addItem(draft)}
          onSaved={async () => {
            setAdding(false);
            await onChanged();
          }}
          onCancel={() => setAdding(false)}
        />
      ) : (
        <button type="button" className="link" onClick={() => setAdding(true)}>
          + Add a Menu Item to {display(category.name)}
        </button>
      )}
    </section>
  );
}

function ItemRow({
  api,
  item,
  categories,
  media,
  handle,
  onChanged,
}: {
  api: MenuEditorApi;
  item: EditorItem;
  categories: EditorCategory[];
  media: Media;
  handle: ReactNode;
  onChanged: () => Promise<void>;
}) {
  const [editing, setEditing] = useState(false);

  if (editing) {
    return (
      <div className="item-edit">
        <ItemPhotos api={api} item={item} most={media.mostPhotos} onChanged={onChanged} />
        {(media.videoAllowed || item.video) && <ItemVideo api={api} item={item} onChanged={onChanged} />}
        <ItemForm
          categories={categories}
          initial={item}
          submitLabel="Save"
          onSave={(draft) => api.updateItem(item.id, draft)}
          onSaved={async () => {
            setEditing(false);
            await onChanged();
          }}
          onCancel={() => setEditing(false)}
        />
      </div>
    );
  }

  const thumbnail = item.photos[0]?.thumbnailUrl;

  return (
    <div className={item.hidden ? "item hidden" : "item"} data-testid="editor-item">
      {handle}
      {thumbnail ? <img className="thumb" src={thumbnail} alt="" width={64} height={48} /> : <span className="thumb" />}
      <span className="name">
        {item.name.en ?? "—"} <span lang="bn">{item.name.bn ?? ""}</span>
        {item.hidden && <em> · Hidden</em>}
        {item.recommended && <em> · ★ Recommended</em>}
        {item.soldOut && <em> · Sold Out</em>}
      </span>
      <span>{formatTaka(item.pricePoisha)}</span>
      <button type="button" className="link" onClick={() => setEditing(true)}>
        Edit
      </button>
    </div>
  );
}

/** How often the editor looks again while Khaidai is still making a photo's sizes. */
const PROCESSING_CHECK_MS = 2_000;

/**
 * A Menu Item's photos, up to the most Khaidai Admin allows: taken with the phone's camera or picked from its
 * gallery, then cropped to 4:3 and compressed here before they are sent. Each is saved at once, not with the Menu
 * Item's Save. The first is the Menu Item's thumbnail on the Menu.
 */
function ItemPhotos({
  api,
  item,
  most,
  onChanged,
}: {
  api: MenuEditorApi;
  item: EditorItem;
  most: number;
  onChanged: () => Promise<void>;
}) {
  const { error, busy, run } = useSubmit();
  const [unreadable, setUnreadable] = useState(false);
  const name = display(item.name);
  const ids = item.photos.map((p) => p.id);

  // Guests see a photo once its sizes are made, which takes a few seconds; until then, keep checking.
  const processing = item.photos.some((p) => p.thumbnailUrl === null);
  useEffect(() => {
    if (!processing) {
      return;
    }

    const check = setTimeout(() => void onChanged(), PROCESSING_CHECK_MS);

    return () => clearTimeout(check);
  }, [processing, item.photos, onChanged]);

  const add = async (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = "";
    setUnreadable(false);
    if (!file) {
      return;
    }

    const photo = await photoForUpload(file);
    if (!photo) {
      setUnreadable(true);
      return;
    }

    await run(() => api.addPhoto(item.id, photo), onChanged);
  };

  return (
    <fieldset className="photos">
      <legend>
        Photos{" "}
        <small>
          {item.photos.length} of {most} · the first is the thumbnail on the Menu
        </small>
      </legend>

      <ol>
        {item.photos.map((photo, i) => (
          <li key={photo.id}>
            {photo.thumbnailUrl ? (
              <img src={photo.thumbnailUrl} alt={`Photo ${i + 1} of ${name}`} width={160} height={120} />
            ) : (
              <span className="processing">Getting it ready…</span>
            )}
            {i > 0 && (
              <button
                type="button"
                className="link"
                disabled={busy}
                onClick={() => void run(() => api.orderPhotos(item.id, [photo.id, ...ids.filter((id) => id !== photo.id)]), onChanged)}
              >
                Make first
              </button>
            )}
            <button
              type="button"
              className="link danger"
              disabled={busy}
              onClick={() => void run(() => api.removePhoto(item.id, photo.id), onChanged)}
            >
              Remove photo
            </button>
          </li>
        ))}
      </ol>

      {item.photos.length < most && (
        <label className="add-photo">
          {busy ? "Sending the photo…" : "Add a photo"}
          {/* No `capture`: phones then offer both the camera and the gallery. */}
          <input type="file" accept="image/*" disabled={busy} onChange={(e) => void add(e)} />
        </label>
      )}

      {unreadable && (
        <p className="error" role="alert">
          That file isn't a photo. Take one with the camera, or pick one from the gallery.
        </p>
      )}
      <Problem error={error} />
    </fieldset>
  );
}

/** Seconds as a Manager reads them: "4 s", "12.5 s". */
const secondsLabel = (seconds: number) => `${Math.round(seconds * 10) / 10} s`;

/**
 * A Menu Item's one video: filmed with the phone's camera or picked from its gallery, trimmed here to 15 seconds
 * when it is longer, then sent. It is saved at once, not with the Menu Item's Save. Once Khaidai has made its sizes, a
 * Manager can pause it at the best moment and make that its poster.
 */
function ItemVideo({ api, item, onChanged }: { api: MenuEditorApi; item: EditorItem; onChanged: () => Promise<void> }) {
  const { error, busy, run } = useSubmit();
  const [problem, setProblem] = useState<string | null>(null);
  const [toTrim, setToTrim] = useState<{ file: File; seconds: number } | null>(null);
  const [step, setStep] = useState<string | null>(null);
  const tips = useRef<HTMLDialogElement>(null);
  const player = useRef<HTMLVideoElement>(null);
  const name = display(item.name);
  const video = item.video;

  // Guests see a video once its sizes are made, and a new poster once it is made; until then, keep checking.
  const processing = video !== null && (video.playUrl === null || video.posterPending);
  useEffect(() => {
    if (!processing) {
      return;
    }

    const check = setTimeout(() => void onChanged(), PROCESSING_CHECK_MS);

    return () => clearTimeout(check);
  }, [processing, video, onChanged]);

  const send = async (file: Blob) => {
    setStep("Sending the video…");
    await run(() => api.addVideo(item.id, file), onChanged);
    setStep(null);
  };

  const pick = async (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = "";
    setProblem(null);
    if (!file) {
      return;
    }

    const seconds = await videoLength(file);
    if (seconds === null) {
      setProblem("That file isn't a video. Film one with the camera, or pick one from the gallery.");
    } else if (seconds <= MOST_VIDEO_SECONDS) {
      await send(typedVideo(file));
    } else {
      setToTrim({ file, seconds });
    }
  };

  const trim = async (file: File, start: number) => {
    setStep("Trimming the video… The first time, this fetches Khaidai's trimmer, about 30 MB.");
    const trimmed = await trimmedVideo(file, start).catch(() => null);
    setToTrim(null);
    if (!trimmed) {
      setStep(null);
      setProblem("Khaidai couldn't trim that video. Try another, or trim it on the phone first.");
      return;
    }

    await send(trimmed);
  };

  return (
    <fieldset className="video">
      <legend>
        Video <small>one, at most {MOST_VIDEO_SECONDS} seconds · Guests tap to play it</small>
      </legend>

      <button type="button" className="link" onClick={() => tips.current?.showModal()}>
        Filming tips
      </button>
      <FilmingTips dialog={tips} />

      {video ? (
        <div className="current">
          {video.playUrl ? (
            <video
              ref={player}
              src={video.playUrl}
              poster={video.posterUrl ?? undefined}
              aria-label={`Video of ${name}`}
              controls
              muted
              playsInline
              preload="metadata"
              width={320}
            />
          ) : (
            <span className="processing">Getting it ready…</span>
          )}
          <p>
            {secondsLabel(video.seconds)} · poster at {secondsLabel(video.posterAtSeconds)}
            {video.posterPending && video.playUrl && " · making the new poster…"}
          </p>
          {video.playUrl && (
            <button
              type="button"
              className="link"
              disabled={busy}
              onClick={() => void run(() => api.changePoster(item.id, player.current?.currentTime ?? 0), onChanged)}
            >
              Use this moment as the poster
            </button>
          )}
          <button
            type="button"
            className="link danger"
            disabled={busy}
            onClick={() => void run(() => api.removeVideo(item.id), onChanged)}
          >
            Remove video
          </button>
        </div>
      ) : toTrim ? (
        <Trimmer
          file={toTrim.file}
          seconds={toTrim.seconds}
          busy={step !== null}
          onTrim={(start) => void trim(toTrim.file, start)}
          onCancel={() => setToTrim(null)}
        />
      ) : (
        <label className="add-photo">
          {step ?? "Add a video"}
          {/* No `capture`: phones then offer both the camera and the gallery. */}
          <input type="file" accept="video/*" disabled={step !== null} onChange={(e) => void pick(e)} />
        </label>
      )}

      {step && toTrim && <p role="status">{step}</p>}
      {problem && (
        <p className="error" role="alert">
          {problem}
        </p>
      )}
      <Problem error={error} />
    </fieldset>
  );
}

/**
 * Picks which 15 seconds of a longer video to keep: the Manager slides the start, and the preview jumps there.
 */
function Trimmer({
  file,
  seconds,
  busy,
  onTrim,
  onCancel,
}: {
  file: File;
  seconds: number;
  busy: boolean;
  onTrim: (start: number) => void;
  onCancel: () => void;
}) {
  const [start, setStart] = useState(0);
  const [url, setUrl] = useState<string | null>(null);
  const preview = useRef<HTMLVideoElement>(null);
  const latest = Math.max(0, seconds - MOST_VIDEO_SECONDS);

  useEffect(() => {
    const objectUrl = URL.createObjectURL(file);
    setUrl(objectUrl);

    return () => URL.revokeObjectURL(objectUrl);
  }, [file]);

  return (
    <div className="trimmer">
      <p>
        This video is {secondsLabel(seconds)}. Pick the {MOST_VIDEO_SECONDS} seconds to keep.
      </p>
      {url && <video ref={preview} src={url} muted playsInline controls preload="metadata" width={320} />}
      <Field label="Start at (seconds)">
        <input
          type="range"
          min={0}
          max={latest}
          step={0.1}
          value={start}
          disabled={busy}
          onChange={(e) => {
            const at = Number(e.target.value);
            setStart(at);
            if (preview.current) {
              preview.current.currentTime = at;
            }
          }}
        />
      </Field>
      <p>
        Keeps {secondsLabel(start)} to {secondsLabel(Math.min(seconds, start + MOST_VIDEO_SECONDS))}
      </p>
      <button type="button" disabled={busy} onClick={() => onTrim(start)}>
        Trim to {MOST_VIDEO_SECONDS} seconds and send
      </button>
      <button type="button" className="link" disabled={busy} onClick={onCancel}>
        Cancel
      </button>
    </div>
  );
}

/** How to film a dish with a phone so it looks good on the Menu, in the few seconds a Guest watches. */
function FilmingTips({ dialog }: { dialog: RefObject<HTMLDialogElement | null> }) {
  return (
    <dialog ref={dialog} className="filming-tips" aria-labelledby="filming-tips-title">
      <h2 id="filming-tips-title">Filming tips</h2>
      <ul>
        <li>Film by a window or under a bright white light, not a yellow bulb.</li>
        <li>Hold the phone sideways: the Menu shows videos wider than tall.</li>
        <li>Get close, so the dish fills the screen.</li>
        <li>Show it moving: steam rising, sauce pouring, a spoon lifting rice.</li>
        <li>Rest your elbows on the table, or the phone on a glass, to keep it steady.</li>
        <li>Keep it to {MOST_VIDEO_SECONDS} seconds. Khaidai trims a longer video, and you pick which part to keep.</li>
        <li>Guests start it with the sound off, so it doesn't need talking or music.</li>
      </ul>
      <button type="button" onClick={() => dialog.current?.close()}>
        Got it
      </button>
    </dialog>
  );
}

const newItem = (categoryId: string): MenuItemDraft => ({
  categoryId,
  name: EMPTY,
  shortDescription: EMPTY,
  longDescription: EMPTY,
  ingredients: EMPTY,
  pricePoisha: 0,
  servesMin: null,
  servesMax: null,
  hidden: false,
  optionGroups: [],
  tags: [],
  spiceLevel: null,
  recommended: false,
});

const toNumber = (text: string) => (text.trim() === "" ? null : Number(text));

/** "From" and the optional "to" of serves-N, as typed; one number alone means exactly that many. */
const servesFields = (min: number | null, max: number | null) => ({
  servesFrom: min?.toString() ?? "",
  servesTo: max !== null && max !== min ? String(max) : "",
});

/** An Option as typed in the form: numbers stay text until saved. `key` tells rows apart before they have ids. */
type OptionForm = { key: string; id: string | null; name: Bilingual; adds: string; servesFrom: string; servesTo: string };

type GroupForm = {
  key: string;
  id: string | null;
  name: Bilingual;
  pickSeveral: boolean;
  required: boolean;
  maxPicks: string;
  options: OptionForm[];
};

const newKey = () => crypto.randomUUID();

const newOption = (): OptionForm => ({ key: newKey(), id: null, name: EMPTY, adds: "", servesFrom: "", servesTo: "" });

const newGroup = (): GroupForm => ({
  key: newKey(),
  id: null,
  name: EMPTY,
  pickSeveral: false,
  required: false,
  maxPicks: "",
  options: [newOption()],
});

const groupForms = (groups: EditorOptionGroup[]): GroupForm[] =>
  groups.map((g) => ({
    key: newKey(),
    id: g.id,
    name: g.name,
    pickSeveral: g.pickSeveral,
    required: g.required,
    maxPicks: g.maxPicks?.toString() ?? "",
    options: g.options.map((o) => ({
      key: newKey(),
      id: o.id,
      name: o.name,
      adds: o.priceAdditionPoisha ? String(takaFromPoisha(o.priceAdditionPoisha)) : "",
      ...servesFields(o.servesMin, o.servesMax),
    })),
  }));

const optionGroups = (forms: GroupForm[]): EditorOptionGroup[] =>
  forms.map((g) => ({
    id: g.id,
    name: g.name,
    pickSeveral: g.pickSeveral,
    required: g.required,
    maxPicks: g.pickSeveral ? toNumber(g.maxPicks) : null,
    options: g.options.map((o) => ({
      id: o.id,
      name: o.name,
      priceAdditionPoisha: poishaFromTaka(Number(o.adds || 0)),
      servesMin: toNumber(o.servesFrom),
      servesMax: toNumber(o.servesTo),
    })),
  }));

function ItemForm({
  categories,
  initial,
  submitLabel,
  onSave,
  onSaved,
  onCancel,
}: {
  categories: EditorCategory[];
  initial: MenuItemDraft;
  submitLabel: string;
  onSave: (draft: MenuItemDraft) => Promise<Outcome<unknown>>;
  onSaved: () => Promise<void>;
  onCancel: () => void;
}) {
  const [draft, setDraft] = useState<MenuItemDraft>(initial);
  // The price is typed in taka; the API counts it in poisha.
  const [price, setPrice] = useState(initial.pricePoisha ? String(takaFromPoisha(initial.pricePoisha)) : "");
  const [servesFrom, setServesFrom] = useState(servesFields(initial.servesMin, initial.servesMax).servesFrom);
  const [servesTo, setServesTo] = useState(servesFields(initial.servesMin, initial.servesMax).servesTo);
  const [groups, setGroups] = useState(() => groupForms(initial.optionGroups));
  const { error, busy, submit } = useSubmit();

  const change = (patch: Partial<MenuItemDraft>) => setDraft({ ...draft, ...patch });

  const save = (e: FormEvent) =>
    submit(
      e,
      () =>
        onSave({
          categoryId: draft.categoryId,
          name: draft.name,
          shortDescription: draft.shortDescription,
          longDescription: draft.longDescription,
          ingredients: draft.ingredients,
          hidden: draft.hidden,
          tags: draft.tags,
          spiceLevel: draft.spiceLevel,
          recommended: draft.recommended,
          pricePoisha: poishaFromTaka(Number(price)),
          servesMin: toNumber(servesFrom),
          // Left empty, the API takes "serves N" as exactly N.
          servesMax: toNumber(servesTo),
          optionGroups: optionGroups(groups),
        }),
      onSaved,
    );

  return (
    <form onSubmit={save} className="item-form">
      <Field label="Category">
        <select value={draft.categoryId} onChange={(e) => change({ categoryId: e.target.value })}>
          {categories.map((c) => (
            <option key={c.id} value={c.id}>
              {display(c.name)}
            </option>
          ))}
        </select>
      </Field>
      <BilingualInputs label="Name" value={draft.name} onChange={(name) => change({ name })} />
      <BilingualInputs
        label="Short description"
        value={draft.shortDescription}
        onChange={(shortDescription) => change({ shortDescription })}
      />
      <BilingualInputs
        label="Long description"
        multiline
        value={draft.longDescription}
        onChange={(longDescription) => change({ longDescription })}
      />
      <BilingualInputs
        label="Ingredients"
        value={draft.ingredients}
        onChange={(ingredients) => change({ ingredients })}
      />
      <div className="pair">
        <Field label="Price (taka)">
          <input type="number" inputMode="numeric" min={0} step={1} required value={price} onChange={(e) => setPrice(e.target.value)} />
        </Field>
        <Field label="Serves">
          <input type="number" inputMode="numeric" min={1} step={1} value={servesFrom} onChange={(e) => setServesFrom(e.target.value)} />
        </Field>
        <Field label="to (optional)">
          <input type="number" inputMode="numeric" min={1} step={1} value={servesTo} onChange={(e) => setServesTo(e.target.value)} />
        </Field>
      </div>
      <label className="check">
        <input type="checkbox" checked={draft.hidden} onChange={(e) => change({ hidden: e.target.checked })} />
        Hidden: Guests don't see it
      </label>
      <fieldset className="choice">
        <legend>Tags</legend>
        {MENU_TAGS.map((tag) => (
          <label key={tag}>
            <input
              type="checkbox"
              checked={draft.tags.includes(tag)}
              onChange={(e) =>
                change({ tags: MENU_TAGS.filter((t) => (t === tag ? e.target.checked : draft.tags.includes(t))) })
              }
            />
            {tagLabel(tag, "en")}
          </label>
        ))}
      </fieldset>
      <Field label="Spice level">
        <select
          value={draft.spiceLevel ?? ""}
          onChange={(e) => change({ spiceLevel: e.target.value === "" ? null : Number(e.target.value) })}
        >
          <option value="">Not said</option>
          {Array.from({ length: MAX_SPICE_LEVEL + 1 }, (_, level) => (
            <option key={level} value={level}>
              {level} · {spiceLabel(level, "en")}
            </option>
          ))}
        </select>
      </Field>
      <label className="check">
        <input
          type="checkbox"
          checked={draft.recommended}
          onChange={(e) => change({ recommended: e.target.checked })}
        />
        Recommended: highlighted to Guests (at most 5)
      </label>
      <OptionGroupsFields groups={groups} onChange={setGroups} />
      <Problem error={error} />
      <div className="actions">
        <button type="submit" disabled={busy || (!draft.name.en?.trim() && !draft.name.bn?.trim())}>
          {submitLabel}
        </button>
        <button type="button" className="link" onClick={onCancel}>
          Cancel
        </button>
      </div>
    </form>
  );
}

/**
 * A Menu Item's Option Groups, such as Portion or Extras, each with its Options. Saved with the Menu Item: a group
 * or Option removed here is removed from the Menu.
 */
function OptionGroupsFields({ groups, onChange }: { groups: GroupForm[]; onChange: (groups: GroupForm[]) => void }) {
  const changeGroup = (key: string, patch: Partial<GroupForm>) =>
    onChange(groups.map((g) => (g.key === key ? { ...g, ...patch } : g)));

  return (
    <fieldset className="option-groups">
      <legend>Option Groups</legend>

      {groups.map((group) => {
        const changeOption = (key: string, patch: Partial<OptionForm>) =>
          changeGroup(group.key, { options: group.options.map((o) => (o.key === key ? { ...o, ...patch } : o)) });

        return (
          <div key={group.key} className="option-group" data-testid="option-group">
            <BilingualInputs label="Group name" value={group.name} onChange={(name) => changeGroup(group.key, { name })} />
            <div className="pair">
              <Field label="Guests pick">
                <select
                  value={group.pickSeveral ? "several" : "one"}
                  onChange={(e) => changeGroup(group.key, { pickSeveral: e.target.value === "several" })}
                >
                  <option value="one">one</option>
                  <option value="several">several</option>
                </select>
              </Field>
              {group.pickSeveral && (
                <Field label="At most (optional)">
                  <input
                    type="number"
                    inputMode="numeric"
                    min={1}
                    step={1}
                    value={group.maxPicks}
                    onChange={(e) => changeGroup(group.key, { maxPicks: e.target.value })}
                  />
                </Field>
              )}
              <label className="check">
                <input
                  type="checkbox"
                  checked={group.required}
                  onChange={(e) => changeGroup(group.key, { required: e.target.checked })}
                />
                Required
              </label>
            </div>

            <div className="options">
              {group.options.map((option) => (
                <div key={option.key} className="option" data-testid="option">
                  <BilingualInputs
                    label="Option name"
                    value={option.name}
                    onChange={(name) => changeOption(option.key, { name })}
                  />
                  <Field label="Adds (taka)">
                    <input
                      type="number"
                      inputMode="numeric"
                      min={0}
                      step={1}
                      value={option.adds}
                      onChange={(e) => changeOption(option.key, { adds: e.target.value })}
                    />
                  </Field>
                  <Field label="Serves instead">
                    <input
                      type="number"
                      inputMode="numeric"
                      min={1}
                      step={1}
                      value={option.servesFrom}
                      onChange={(e) => changeOption(option.key, { servesFrom: e.target.value })}
                    />
                  </Field>
                  <Field label="to (optional)">
                    <input
                      type="number"
                      inputMode="numeric"
                      min={1}
                      step={1}
                      value={option.servesTo}
                      onChange={(e) => changeOption(option.key, { servesTo: e.target.value })}
                    />
                  </Field>
                  <button
                    type="button"
                    className="link danger"
                    onClick={() => changeGroup(group.key, { options: group.options.filter((o) => o.key !== option.key) })}
                  >
                    Remove Option
                  </button>
                </div>
              ))}
              <button
                type="button"
                className="link"
                onClick={() => changeGroup(group.key, { options: [...group.options, newOption()] })}
              >
                + Add an Option
              </button>
            </div>

            <button
              type="button"
              className="link danger"
              onClick={() => onChange(groups.filter((g) => g.key !== group.key))}
            >
              Remove group
            </button>
          </div>
        );
      })}

      <button type="button" className="link" onClick={() => onChange([...groups, newGroup()])}>
        + Add an Option Group
      </button>
    </fieldset>
  );
}

/** A text in English and in Bangla, side by side; either may be left empty. */
function BilingualInputs({
  label,
  value,
  onChange,
  multiline,
}: {
  label: string;
  value: Bilingual;
  onChange: (value: Bilingual) => void;
  multiline?: boolean;
}) {
  const input = (language: Language, name: string) => {
    const props = {
      lang: language,
      value: value[language] ?? "",
      onChange: (e: { target: { value: string } }) => onChange({ ...value, [language]: e.target.value || null }),
    };

    return (
      <Field label={`${label} in ${name}`}>{multiline ? <textarea rows={3} {...props} /> : <input {...props} />}</Field>
    );
  };

  return (
    <div className="pair">
      {input("en", "English")}
      {input("bn", "Bangla")}
    </div>
  );
}
