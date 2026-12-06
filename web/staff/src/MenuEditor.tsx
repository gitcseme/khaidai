import { useCallback, useEffect, useState, type FormEvent, type ReactNode } from "react";
import {
  ApiError,
  formatTaka,
  inLanguage,
  poishaFromTaka,
  takaFromPoisha,
  type Bilingual,
  type EditorCategory,
  type EditorItem,
  type EditorMenu,
  type Language,
  type MenuEdit,
  type MenuEditorApi,
  type MenuItemDraft,
} from "@khaidai/api-client";
import { Field, Problem, useSubmit } from "./forms";
import { Sortable } from "./Sortable";

const EMPTY: Bilingual = { en: null, bn: null };

const display = (text: Bilingual) => inLanguage(text, "en");

const time = (iso: string) => new Date(iso).toLocaleString([], { dateStyle: "medium", timeStyle: "short" });

/**
 * The Menu editor: Categories and Menu Items in Bangla and English, ordered by dragging. Managers and Owners use
 * it in the Staff app at /menu; Khaidai Admin uses the same editor for any Restaurant from the back office.
 * Every change is recorded against whoever made it, and Guests see it at once.
 */
export function MenuEditor({ api, onSignedOut }: { api: MenuEditorApi; onSignedOut: () => void }) {
  // undefined: still loading; null: whoever is signed in may not edit this Menu.
  const [menu, setMenu] = useState<EditorMenu | null | undefined>(undefined);
  const [edits, setEdits] = useState<MenuEdit[]>([]);
  const [problem, setProblem] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      const [loaded, history] = await Promise.all([api.getMenu(), api.getEdits()]);
      setMenu(loaded);
      setEdits(history);
    } catch (e) {
      if (e instanceof ApiError && e.status === 401) {
        onSignedOut();
      } else if (e instanceof ApiError && (e.status === 403 || e.status === 404)) {
        setMenu(null);
      } else {
        throw e;
      }
    }
  }, [api, onSignedOut]);

  useEffect(() => {
    void load();
  }, [load]);

  /** Saves a change made straight from the list (a new order, the language), then shows the Menu as saved. */
  const save = async (change: () => Promise<unknown>) => {
    setProblem(null);
    try {
      await change();
    } catch (e) {
      setProblem(e instanceof ApiError ? e.message : "Couldn't reach Khaidai. Check the connection and try again.");
    }
    await load();
  };

  if (menu === undefined) {
    return <p className="empty">Loading the Menu…</p>;
  }

  if (menu === null) {
    return <p className="empty">Only Managers and Owners edit the Menu.</p>;
  }

  return (
    <main className="menu-editor">
      <h1>Menu</h1>

      <DefaultLanguage
        language={menu.defaultLanguage}
        onChange={(language) => void save(() => api.setDefaultLanguage(language))}
      />

      <AddCategory api={api} onAdded={load} />

      <Problem error={problem} />

      <Sortable
        items={menu.categories}
        label={(c) => display(c.name)}
        onReorder={(ids) => void save(() => api.orderCategories(ids))}
        className="categories"
      >
        {(category, handle) => (
          <CategoryPanel
            api={api}
            category={category}
            categories={menu.categories}
            handle={handle}
            onChanged={load}
            onReorder={(ids) => void save(() => api.orderItems(category.id, ids))}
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

function AddCategory({ api, onAdded }: { api: MenuEditorApi; onAdded: () => Promise<void> }) {
  const [name, setName] = useState<Bilingual>(EMPTY);
  const { error, busy, run } = useSubmit();

  const submit = (e: FormEvent) =>
    run(e, async () => {
      await api.addCategory(name);
      setName(EMPTY);
      await onAdded();
    });

  return (
    <section className="panel">
      <h2>Add a Category</h2>
      <form onSubmit={submit} className="inline">
        <BilingualInputs label="Category name" value={name} onChange={setName} />
        <Problem error={error} />
        <button type="submit" disabled={busy || (!name.en?.trim() && !name.bn?.trim())}>
          Add Category
        </button>
      </form>
    </section>
  );
}

function CategoryPanel({
  api,
  category,
  categories,
  handle,
  onChanged,
  onReorder,
}: {
  api: MenuEditorApi;
  category: EditorCategory;
  categories: EditorCategory[];
  handle: ReactNode;
  onChanged: () => Promise<void>;
  onReorder: (ids: string[]) => void;
}) {
  const [renaming, setRenaming] = useState(false);
  const [name, setName] = useState(category.name);
  const [adding, setAdding] = useState(false);
  const { error, busy, run } = useSubmit();

  const rename = (e: FormEvent) =>
    run(e, async () => {
      await api.renameCategory(category.id, name);
      setRenaming(false);
      await onChanged();
    });

  return (
    <section className="panel category" data-testid="category">
      <div className="head">
        {handle}
        <h2>
          {category.name.en ?? "—"} <span lang="bn">{category.name.bn ?? "—"}</span>
        </h2>
        <button
          type="button"
          className="link"
          onClick={() => {
            setName(category.name);
            setRenaming(!renaming);
          }}
        >
          Rename
        </button>
      </div>

      {renaming && (
        <form onSubmit={rename} className="inline">
          <BilingualInputs label="Category name" value={name} onChange={setName} />
          <Problem error={error} />
          <button type="submit" disabled={busy}>
            Save name
          </button>
        </form>
      )}

      <Sortable items={category.items} label={(i) => display(i.name)} onReorder={onReorder} className="items">
        {(item, itemHandle) => (
          <ItemRow api={api} item={item} categories={categories} handle={itemHandle} onChanged={onChanged} />
        )}
      </Sortable>

      {adding ? (
        <ItemForm
          categories={categories}
          initial={newItem(category.id)}
          submitLabel="Add Menu Item"
          onSave={async (draft) => {
            await api.addItem(draft);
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
  handle,
  onChanged,
}: {
  api: MenuEditorApi;
  item: EditorItem;
  categories: EditorCategory[];
  handle: ReactNode;
  onChanged: () => Promise<void>;
}) {
  const [editing, setEditing] = useState(false);

  if (editing) {
    return (
      <ItemForm
        categories={categories}
        initial={item}
        submitLabel="Save"
        onSave={async (draft) => {
          await api.updateItem(item.id, draft);
          setEditing(false);
          await onChanged();
        }}
        onCancel={() => setEditing(false)}
      />
    );
  }

  return (
    <div className={item.hidden ? "item hidden" : "item"} data-testid="editor-item">
      {handle}
      <span className="name">
        {item.name.en ?? "—"} <span lang="bn">{item.name.bn ?? ""}</span>
        {item.hidden && <em> · Hidden</em>}
      </span>
      <span>{formatTaka(item.pricePoisha)}</span>
      <button type="button" className="link" onClick={() => setEditing(true)}>
        Edit
      </button>
    </div>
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
});

const toNumber = (text: string) => (text.trim() === "" ? null : Number(text));

function ItemForm({
  categories,
  initial,
  submitLabel,
  onSave,
  onCancel,
}: {
  categories: EditorCategory[];
  initial: MenuItemDraft;
  submitLabel: string;
  onSave: (draft: MenuItemDraft) => Promise<void>;
  onCancel: () => void;
}) {
  const [draft, setDraft] = useState<MenuItemDraft>(initial);
  // The price is typed in taka; the API counts it in poisha.
  const [price, setPrice] = useState(initial.pricePoisha ? String(takaFromPoisha(initial.pricePoisha)) : "");
  const [servesFrom, setServesFrom] = useState(initial.servesMin?.toString() ?? "");
  const [servesTo, setServesTo] = useState(
    initial.servesMax !== null && initial.servesMax !== initial.servesMin ? String(initial.servesMax) : "",
  );
  const { error, busy, run } = useSubmit();

  const change = (patch: Partial<MenuItemDraft>) => setDraft({ ...draft, ...patch });

  const submit = (e: FormEvent) =>
    run(e, () =>
      onSave({
        ...draft,
        pricePoisha: poishaFromTaka(Number(price)),
        servesMin: toNumber(servesFrom),
        // Left empty, the API takes "serves N" as exactly N.
        servesMax: toNumber(servesTo),
      }),
    );

  return (
    <form onSubmit={submit} className="item-form">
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
