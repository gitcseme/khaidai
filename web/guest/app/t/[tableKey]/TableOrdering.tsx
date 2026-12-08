"use client";

import { useEffect, useMemo, useState, type FormEvent } from "react";
import {
  canOrder,
  picked,
  formatTaka,
  getJoined,
  inLanguage,
  joinTable,
  MAX_NOTE_LENGTH,
  mirrorDeviceToken,
  mostPicks,
  sendRound,
  servesLabel,
  spiceLabel,
  TABLE_CODE_LENGTH,
  tagLabel,
  type Bilingual,
  type Language,
  type MenuItem,
  type OptionGroup,
  type TableMenu,
} from "@khaidai/api-client";

/** A Cart line: a Menu Item with its picked Options and note. The same picks and note add up on one line. */
type CartLine = {
  key: string;
  menuItemId: string;
  optionIds: string[];
  note: string | null;
  quantity: number;
};

// rejected: the API refused the Round (its reason, in English, may be shown); unreachable: it may not have arrived.
type SendState =
  | { kind: "idle" }
  | { kind: "sending" }
  | { kind: "sent" }
  | { kind: "rejected"; reason: string | null }
  | { kind: "unreachable" };

// Whether this phone has joined the Table: unknown until the API says (or can't be reached; sending then tells).
type Seat = "unknown" | "joined" | "needsCode";

type TableOrderingProps = {
  tableKey: string;
  menu: TableMenu;
};

/** The Guest's own choice of language, kept on the phone across visits. */
const LANGUAGE_KEY = "kd_language";

const WORDS = {
  en: {
    table: "Table",
    add: "+ Add",
    back: "← Menu",
    ingredients: "Ingredients",
    switchTo: "বাংলা",
    categories: "Categories",
    required: "Required",
    pickUpTo: "Pick up to",
    none: "None",
    note: "Note for the kitchen",
    notePlaceholder: "Such as less oil",
    addToCart: "Add to Cart",
    cart: "Your Cart",
    send: "Send Round to kitchen",
    sending: "Sending…",
    retry: "Retry",
    sent: "Round sent · Waiting for kitchen",
    unreachable: "Not sent. Check your connection and retry.",
    rejected: "Not sent: the kitchen can't take something in your Cart. Change your Cart and send again.",
    filters: "Filters",
    vegetarian: "Vegetarian",
    noBeef: "No beef",
    nothingFits: "Nothing on the Menu fits these filters.",
    recommended: "Recommended",
    soldOut: "Sold out today",
    availableFrom: "available from",
    tableCode: "Enter your Table Code",
    askStaff: "Ask Staff for your Table's 4-digit code.",
    codeLabel: "Table Code",
    join: "Join Table",
    joining: "Checking…",
    wrongCode: "Wrong code. {n} tries left.",
    wrongCodeOneLeft: "Wrong code. 1 try left.",
    lockedOut: "Too many wrong codes. Wait 5 minutes or ask Staff.",
  },
  bn: {
    table: "টেবিল",
    add: "+ যোগ করুন",
    back: "← মেনু",
    ingredients: "উপকরণ",
    switchTo: "English",
    categories: "ক্যাটাগরি",
    required: "আবশ্যক",
    pickUpTo: "সর্বোচ্চ বাছুন",
    none: "কিছু না",
    note: "রান্নাঘরের জন্য নোট",
    notePlaceholder: "যেমন কম তেল",
    addToCart: "কার্টে যোগ করুন",
    cart: "আপনার কার্ট",
    send: "রান্নাঘরে পাঠান",
    sending: "পাঠানো হচ্ছে…",
    retry: "আবার চেষ্টা করুন",
    sent: "পাঠানো হয়েছে · রান্নাঘরের অপেক্ষায়",
    unreachable: "পাঠানো যায়নি। সংযোগ দেখে আবার চেষ্টা করুন।",
    rejected: "পাঠানো যায়নি: কার্টের কিছু রান্নাঘর এখন নিতে পারছে না। কার্ট বদলে আবার পাঠান।",
    filters: "ফিল্টার",
    vegetarian: "নিরামিষ",
    noBeef: "গরুর মাংস ছাড়া",
    nothingFits: "এই ফিল্টারে মেনুতে কিছু নেই।",
    recommended: "প্রস্তাবিত",
    soldOut: "আজ শেষ",
    availableFrom: "পাওয়া যাবে",
    tableCode: "আপনার টেবিল কোড দিন",
    askStaff: "টেবিলের ৪ সংখ্যার কোডের জন্য স্টাফকে জিজ্ঞাসা করুন।",
    codeLabel: "টেবিল কোড",
    join: "টেবিলে যোগ দিন",
    joining: "দেখা হচ্ছে…",
    wrongCode: "ভুল কোড। আর {n} বার চেষ্টা করা যাবে।",
    wrongCodeOneLeft: "ভুল কোড। আর ১ বার চেষ্টা করা যাবে।",
    lockedOut: "অনেকবার ভুল কোড দেওয়া হয়েছে। ৫ মিনিট অপেক্ষা করুন বা স্টাফকে জিজ্ঞাসা করুন।",
  },
} satisfies Record<Language, Record<string, string>>;

type Words = (typeof WORDS)[Language];

/** What the Guest has asked to see: only Vegetarian Menu Items, only those without beef, or both. */
type Filters = { vegetarian: boolean; noBeef: boolean };

const fits = (item: MenuItem, filters: Filters) =>
  (!filters.vegetarian || item.tags.includes("Vegetarian")) && (!filters.noBeef || !item.tags.includes("ContainsBeef"));

const toBanglaDigits = (text: string) => text.replace(/[0-9]/g, (d) => "০১২৩৪৫৬৭৮৯"[Number(d)]);

/** Why a Menu Item can't be added now, "Sold out today" or "available from 7:00"; null when it can. */
function whyNotOrderable(item: MenuItem, language: Language, words: Words): string | null {
  if (item.soldOut) {
    return words.soldOut;
  }

  if (item.availableFrom === null) {
    return null;
  }

  const time = item.availableFrom.replace(/^0(?=\d:)/, "");

  return language === "bn" ? `${toBanglaDigits(time)} থেকে ${words.availableFrom}` : `${words.availableFrom} ${time}`;
}

/** A Menu Item's badges and tags, the same on its Menu row and its detail page. */
function Labels({ item, language, words }: { item: MenuItem; language: Language; words: Words }) {
  const spice = spiceLabel(item.spiceLevel, language);
  if (!item.recommended && item.tags.length === 0 && spice === null) {
    return null;
  }

  return (
    <span className="labels">
      {item.recommended && <span className="badge">★ {words.recommended}</span>}
      {item.tags.map((tag) => (
        <span key={tag} className={`tag ${tag}`}>
          {tagLabel(tag, language)}
        </span>
      ))}
      {spice && <span className="tag spice">{spice}</span>}
    </span>
  );
}

const lineKey = (menuItemId: string, optionIds: string[], note: string | null) =>
  JSON.stringify([menuItemId, [...optionIds].sort(), note ?? ""]);

export function TableOrdering({ tableKey, menu }: TableOrderingProps) {
  const [language, setLanguage] = useState<Language>(menu.defaultLanguage);
  const [cart, setCart] = useState<CartLine[]>([]);
  const [state, setState] = useState<SendState>({ kind: "idle" });
  const [openItemId, setOpenItemId] = useState<string | null>(null);
  const [filters, setFilters] = useState<Filters>({ vegetarian: false, noBeef: false });

  // The id of a Round that hasn't been confirmed yet; reused on Retry so the kitchen gets it once.
  const [pendingRoundId, setPendingRoundId] = useState<string | null>(null);

  const items = useMemo(() => new Map(menu.categories.flatMap((c) => c.items).map((i) => [i.id, i])), [menu]);
  const openItem = (openItemId && items.get(openItemId)) || null;
  const words = WORDS[language];
  const t = (text: Bilingual) => inLanguage(text, language);

  const [seat, setSeat] = useState<Seat>("unknown");

  // Gives this phone its device token (httpOnly cookie) and mirrors it in local storage, then asks whether it has
  // joined the Table already: after a refresh or a dropped connection it stays joined, without the code again.
  useEffect(() => {
    void mirrorDeviceToken().then(async () => {
      const joined = await getJoined(tableKey);
      if (joined.kind === "ok") {
        setSeat(joined.value.joined ? "joined" : "needsCode");
      }
    });
  }, [tableKey]);

  // After the first render, so the server's HTML (in the Restaurant's default language) matches.
  useEffect(() => {
    const chosenLanguage = localStorage.getItem(LANGUAGE_KEY);
    if (chosenLanguage === "en" || chosenLanguage === "bn") {
      setLanguage(chosenLanguage);
    }
  }, []);

  // A Menu Item's detail page is a step in the phone's history, so Back returns to the Menu.
  useEffect(() => {
    const onBack = () => setOpenItemId(new URLSearchParams(location.search).get("item"));
    onBack();
    addEventListener("popstate", onBack);

    return () => removeEventListener("popstate", onBack);
  }, []);

  useEffect(() => {
    document.documentElement.lang = language;
  }, [language]);

  const switchLanguage = () => {
    const next: Language = language === "en" ? "bn" : "en";
    localStorage.setItem(LANGUAGE_KEY, next);
    setLanguage(next);
  };

  const openDetail = (id: string) => {
    history.pushState(null, "", `?item=${encodeURIComponent(id)}`);
    setOpenItemId(id);
    scrollTo(0, 0);
  };

  const unitPrice = (line: CartLine) => {
    const item = items.get(line.menuItemId);

    return item ? picked(item, line.optionIds).unitPricePoisha : 0;
  };

  // The Menu as filtered: a Category left with nothing that fits isn't shown.
  const shown = menu.categories
    .map((category) => ({ category, items: category.items.filter((item) => fits(item, filters)) }))
    .filter(({ items }) => items.length > 0);

  const count = cart.reduce((sum, l) => sum + l.quantity, 0);
  const total = cart.reduce((sum, l) => sum + unitPrice(l) * l.quantity, 0);

  /** Adds `delta` to the line with these picks and note, starting it if it isn't in the Cart yet. */
  const changeLine = (menuItemId: string, optionIds: string[], note: string | null, delta: number) => {
    setState({ kind: "idle" });
    setPendingRoundId(null);

    const key = lineKey(menuItemId, optionIds, note);
    setCart((current) => {
      const line = current.find((l) => l.key === key);
      const next = line
        ? current.map((l) => (l.key === key ? { ...l, quantity: l.quantity + delta } : l))
        : [...current, { key, menuItemId, optionIds, note, quantity: delta }];

      return next.filter((l) => l.quantity > 0);
    });
  };

  const send = async () => {
    const roundId = pendingRoundId ?? crypto.randomUUID();
    setPendingRoundId(roundId);
    setState({ kind: "sending" });

    const lines = cart.map(({ menuItemId, quantity, optionIds, note }) => ({ menuItemId, quantity, optionIds, note }));

    const outcome = await sendRound(tableKey, roundId, lines);

    switch (outcome.kind) {
      case "ok":
        setCart([]);
        setPendingRoundId(null);
        setState({ kind: "sent" });
        break;
      case "unreachable":
        // It may have arrived: Retry sends the same id, so the kitchen gets it once.
        setState({ kind: "unreachable" });
        break;
      case "forbidden":
        // The phone hasn't joined this visit (or the visit moved on): the Cart waits for the Table Code.
        setPendingRoundId(null);
        setState({ kind: "idle" });
        setSeat("needsCode");
        break;
      default:
        // Refused: sending the same Cart again won't help, and a changed Cart is a new Round.
        setPendingRoundId(null);
        setState({ kind: "rejected", reason: "message" in outcome ? outcome.message : null });
    }
  };

  const sendLabel =
    state.kind === "sending"
      ? words.sending
      : state.kind === "unreachable"
        ? words.retry
        : `${words.send} · ${count} · ${formatTaka(total)}`;

  /** A Menu row's control: a plain Menu Item is added in place; one with Option Groups opens to ask them. */
  const rowControl = (item: MenuItem) => {
    const whyNot = whyNotOrderable(item, language, words);
    if (whyNot) {
      return <span className="why-not">{whyNot}</span>;
    }

    if (item.optionGroups.length > 0) {
      return (
        <button className="add" aria-label={`Add ${t(item.name)}`} onClick={() => openDetail(item.id)}>
          {words.add}
        </button>
      );
    }

    const plain = cart.find((l) => l.key === lineKey(item.id, [], null));

    return (
      <Quantity
        addLabel={words.add}
        labels={{ add: `Add ${t(item.name)}`, more: `Add one more ${t(item.name)}`, less: `Remove one ${t(item.name)}` }}
        quantity={plain?.quantity ?? 0}
        onChange={(delta) => changeLine(item.id, [], null, delta)}
      />
    );
  };

  return (
    <main lang={language}>
      <header className="top">
        <div>
          <h1>{t(menu.restaurant)}</h1>
          <p>
            {words.table} {menu.table}
          </p>
        </div>
        <button type="button" className="lang" lang={language === "en" ? "bn" : "en"} onClick={switchLanguage}>
          {words.switchTo}
        </button>
      </header>

      {openItem ? (
        <ItemDetail
          key={openItem.id}
          item={openItem}
          language={language}
          words={words}
          onAdd={(optionIds, note) => {
            changeLine(openItem.id, optionIds, note, 1);
            history.back();
          }}
        />
      ) : (
        <>
          <nav className="chips" aria-label={words.categories}>
            {shown.map(({ category }) => (
              <a key={category.id} href={`#c-${category.id}`}>
                {t(category.name)}
              </a>
            ))}
          </nav>

          <div className="filters" role="group" aria-label={words.filters}>
            {(["vegetarian", "noBeef"] as const).map((filter) => (
              <button
                key={filter}
                type="button"
                aria-pressed={filters[filter]}
                onClick={() => setFilters({ ...filters, [filter]: !filters[filter] })}
              >
                {words[filter]}
              </button>
            ))}
          </div>

          {shown.length === 0 && <p className="nothing">{words.nothingFits}</p>}

          {shown.map(({ category, items }) => (
            <section key={category.id} id={`c-${category.id}`} className="category">
              <h2>{t(category.name)}</h2>

              {items.map((item) => (
                <div className={canOrder(item) ? "item" : "item greyed"} key={item.id} data-testid="menu-item">
                  <button type="button" className="open" onClick={() => openDetail(item.id)}>
                    <b>{t(item.name)}</b>
                    {t(item.shortDescription) && <span className="short">{t(item.shortDescription)}</span>}
                    <Labels item={item} language={language} words={words} />
                    <span className="meta">
                      {servesLabel(item, language) && <span>{servesLabel(item, language)}</span>}
                      <span className="price">{formatTaka(item.pricePoisha)}</span>
                    </span>
                  </button>
                  {rowControl(item)}
                </div>
              ))}
            </section>
          ))}
        </>
      )}

      <div className="cartbar">
        <div className="inner">
          {cart.length > 0 && (
            <section className="cart" aria-label={words.cart}>
              {cart.map((line) => {
                const item = items.get(line.menuItemId);
                if (!item) {
                  return null;
                }

                const name = t(item.name);
                const { options } = picked(item, line.optionIds);
                // Lines of one Menu Item differ by their Options and note, so their buttons say which.
                const which = [name, ...options.map((o) => t(o.name)), line.note].filter(Boolean).join(", ");

                return (
                  <div key={line.key} className="line" data-testid="cart-line">
                    <div>
                      <b>{name}</b>
                      {options.length > 0 && <small>{options.map((o) => t(o.name)).join(" · ")}</small>}
                      {line.note && <small className="note">“{line.note}”</small>}
                    </div>
                    <Quantity
                      addLabel={words.add}
                      labels={{ add: `${which}: one more`, more: `${which}: one more`, less: `${which}: one less` }}
                      quantity={line.quantity}
                      onChange={(delta) => changeLine(line.menuItemId, line.optionIds, line.note, delta)}
                    />
                  </div>
                );
              })}
            </section>
          )}

          {state.kind === "sent" && <div className="status sent">{words.sent}</div>}
          {state.kind === "unreachable" && <div className="status failed">{words.unreachable}</div>}
          {state.kind === "rejected" && (
            <div className="status failed" role="alert">
              {words.rejected}
              {state.reason && <small lang="en">{state.reason}</small>}
            </div>
          )}

          {seat === "needsCode" ? (
            <TableCodeEntry tableKey={tableKey} language={language} words={words} onJoined={() => setSeat("joined")} />
          ) : (
            <button className="send" disabled={count === 0 || state.kind === "sending"} onClick={send}>
              {sendLabel}
            </button>
          )}
        </div>
      </div>
    </main>
  );
}

/**
 * A Menu Item's detail page: everything about it, its Option Groups to answer and a note to add. The price and
 * serves-N follow the picks, and it can't be added until every required group is answered.
 */
function ItemDetail({
  item,
  language,
  words,
  onAdd,
}: {
  item: MenuItem;
  language: Language;
  words: Words;
  onAdd: (optionIds: string[], note: string | null) => void;
}) {
  const [picks, setPicks] = useState<string[]>([]);
  const [note, setNote] = useState("");
  const t = (text: Bilingual) => inLanguage(text, language);

  const withPicks = picked(item, picks);
  const serves = servesLabel(withPicks.serves, language);
  const whyNot = whyNotOrderable(item, language, words);

  /** Picks within one group: one replaces the other in a pick-one group; several add up to the maximum. */
  const pick = (group: OptionGroup, optionId: string | null, on: boolean) => {
    const others = picks.filter((id) => !group.options.some((o) => o.id === id));
    const inGroup = picks.filter((id) => group.options.some((o) => o.id === id));

    if (!group.pickSeveral) {
      setPicks(optionId ? [...others, optionId] : others);
    } else if (optionId) {
      setPicks(on ? [...picks, optionId] : [...others, ...inGroup.filter((id) => id !== optionId)]);
    }
  };

  return (
    <article className="detail">
      <button type="button" className="back" onClick={() => history.back()}>
        {words.back}
      </button>
      <h2>{t(item.name)}</h2>
      <Labels item={item} language={language} words={words} />
      {whyNot && <p className="why-not">{whyNot}</p>}
      <p className="price">
        <b>{formatTaka(withPicks.unitPricePoisha)}</b>
        {serves && <span className="serves">{serves}</span>}
      </p>
      {t(item.shortDescription) && <p className="short">{t(item.shortDescription)}</p>}
      {t(item.longDescription) && <p className="long">{t(item.longDescription)}</p>}
      {t(item.ingredients) && (
        <section>
          <h3>{words.ingredients}</h3>
          <p>{t(item.ingredients)}</p>
        </section>
      )}

      {item.optionGroups.map((group) => {
        const picked = group.options.filter((o) => picks.includes(o.id)).length;
        const full = picked >= mostPicks(group);

        return (
          <fieldset key={group.id} className="group">
            <legend>
              {t(group.name)}
              <small>
                {group.required ? words.required : ""}
                {group.pickSeveral && group.maxPicks !== null && ` ${words.pickUpTo} ${group.maxPicks}`}
              </small>
            </legend>

            {!group.pickSeveral && !group.required && (
              <label className="pick">
                <input type="radio" name={group.id} checked={picked === 0} onChange={() => pick(group, null, true)} />
                <span>{words.none}</span>
              </label>
            )}

            {group.options.map((option) => {
              const on = picks.includes(option.id);

              return (
                <label key={option.id} className="pick">
                  <input
                    type={group.pickSeveral ? "checkbox" : "radio"}
                    name={group.id}
                    checked={on}
                    disabled={group.pickSeveral && !on && full}
                    onChange={(e) => pick(group, option.id, e.target.checked)}
                  />
                  <span>{t(option.name)}</span>
                  {option.priceAdditionPoisha > 0 && <span className="extra">+ {formatTaka(option.priceAdditionPoisha)}</span>}
                </label>
              );
            })}
          </fieldset>
        );
      })}

      <label className="note-field">
        {words.note}
        <textarea
          rows={2}
          maxLength={MAX_NOTE_LENGTH}
          placeholder={words.notePlaceholder}
          value={note}
          onChange={(e) => setNote(e.target.value)}
        />
      </label>

      <button
        type="button"
        className="send"
        disabled={!withPicks.complete || whyNot !== null}
        onClick={() => onAdd(withPicks.options.map((o) => o.id), note.trim() || null)}
      >
        {words.addToCart} · {formatTaka(withPicks.unitPricePoisha)}
      </button>
    </article>
  );
}

/**
 * Where a phone that hasn't joined the Table enters the Table Code Staff tell the Guests seated there. A wrong code
 * says how many tries are left; after 5, the phone waits 5 minutes.
 */
function TableCodeEntry({
  tableKey,
  language,
  words,
  onJoined,
}: {
  tableKey: string;
  language: Language;
  words: Words;
  onJoined: () => void;
}) {
  const [code, setCode] = useState("");
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);

  const join = async (e: FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setProblem(null);

    const outcome = await joinTable(tableKey, code);
    setBusy(false);

    if (outcome.kind === "ok") {
      onJoined();
      return;
    }

    setCode("");
    if (outcome.kind === "rejected" && outcome.status === 423) {
      setProblem(words.lockedOut);
    } else if (outcome.kind === "rejected" && outcome.triesLeft !== null) {
      setProblem(
        outcome.triesLeft === 1
          ? words.wrongCodeOneLeft
          : words.wrongCode.replace("{n}", language === "bn" ? toBanglaDigits(String(outcome.triesLeft)) : String(outcome.triesLeft)),
      );
    } else if (outcome.kind === "unreachable") {
      setProblem(words.unreachable);
    } else {
      setProblem("message" in outcome ? outcome.message : words.unreachable);
    }
  };

  return (
    <form className="table-code" onSubmit={join}>
      <b>{words.tableCode}</b>
      <small>{words.askStaff}</small>
      <div className="row">
        <input
          aria-label={words.codeLabel}
          inputMode="numeric"
          autoComplete="off"
          pattern={`[0-9]{${TABLE_CODE_LENGTH}}`}
          maxLength={TABLE_CODE_LENGTH}
          required
          value={code}
          onChange={(e) => setCode(e.target.value.replace(/\D/g, ""))}
        />
        <button className="send" type="submit" disabled={busy || code.length !== TABLE_CODE_LENGTH}>
          {busy ? words.joining : words.join}
        </button>
      </div>
      {problem && (
        <p className="status failed" role="alert">
          {problem}
        </p>
      )}
    </form>
  );
}

function Quantity({
  addLabel,
  labels,
  quantity,
  onChange,
}: {
  addLabel: string;
  /** What a screen reader says for each button; tests find them by these. */
  labels: { add: string; more: string; less: string };
  quantity: number;
  onChange: (delta: number) => void;
}) {
  return quantity ? (
    <span className="qty">
      <button aria-label={labels.less} onClick={() => onChange(-1)}>
        −
      </button>
      {quantity}
      <button aria-label={labels.more} onClick={() => onChange(1)}>
        +
      </button>
    </span>
  ) : (
    <button className="add" aria-label={labels.add} onClick={() => onChange(1)}>
      {addLabel}
    </button>
  );
}
