"use client";

import { useEffect, useMemo, useState } from "react";
import {
  formatTaka,
  inLanguage,
  mirrorDeviceToken,
  sendRound,
  servesLabel,
  type Language,
  type MenuItem,
  type TableMenu,
} from "@khaidai/api-client";

type Cart = Record<string, number>;

type SendState = { kind: "idle" } | { kind: "sending" } | { kind: "sent" } | { kind: "failed" };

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
    send: "Send Round to kitchen",
    sending: "Sending…",
    retry: "Retry",
    sent: "Round sent · Waiting for kitchen",
    failed: "Not sent. Check your connection and retry.",
  },
  bn: {
    table: "টেবিল",
    add: "+ যোগ করুন",
    back: "← মেনু",
    ingredients: "উপকরণ",
    switchTo: "English",
    categories: "ক্যাটাগরি",
    send: "রান্নাঘরে পাঠান",
    sending: "পাঠানো হচ্ছে…",
    retry: "আবার চেষ্টা করুন",
    sent: "পাঠানো হয়েছে · রান্নাঘরের অপেক্ষায়",
    failed: "পাঠানো যায়নি। সংযোগ দেখে আবার চেষ্টা করুন।",
  },
} satisfies Record<Language, Record<string, string>>;

export function TableOrdering({ tableKey, menu }: TableOrderingProps) {
  const [language, setLanguage] = useState<Language>(menu.defaultLanguage);
  const [cart, setCart] = useState<Cart>({});
  const [state, setState] = useState<SendState>({ kind: "idle" });
  const [openItemId, setOpenItemId] = useState<string | null>(null);

  // The id of a Round that hasn't been confirmed yet; reused on Retry so the kitchen gets it once.
  const [pendingRoundId, setPendingRoundId] = useState<string | null>(null);

  const items = useMemo(() => menu.categories.flatMap((c) => c.items), [menu]);
  const openItem = items.find((i) => i.id === openItemId) ?? null;
  const words = WORDS[language];
  const t = (text: Parameters<typeof inLanguage>[0]) => inLanguage(text, language);

  // Gives this phone its device token (httpOnly cookie) and mirrors it in local storage.
  useEffect(() => {
    mirrorDeviceToken().catch(() => {});
  }, []);

  // After the first render, so the server's HTML (in the Restaurant's default language) matches.
  useEffect(() => {
    const chosen = localStorage.getItem(LANGUAGE_KEY);
    if (chosen === "en" || chosen === "bn") {
      setLanguage(chosen);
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

  const count = Object.values(cart).reduce((a, b) => a + b, 0);
  const total = items.reduce((sum, i) => sum + i.pricePoisha * (cart[i.id] ?? 0), 0);

  const changeQuantity = (id: string, delta: number) => {
    setState({ kind: "idle" });
    setPendingRoundId(null);

    setCart((current) => {
      const next = { ...current, [id]: (current[id] ?? 0) + delta };
      if (next[id] <= 0) {
        delete next[id];
      }

      return next;
    });
  };

  const send = async () => {
    const roundId = pendingRoundId ?? crypto.randomUUID();
    setPendingRoundId(roundId);
    setState({ kind: "sending" });

    const lines = Object.entries(cart).map(([menuItemId, quantity]) => ({ menuItemId, quantity }));

    try {
      await sendRound(tableKey, roundId, lines);

      setCart({});
      setPendingRoundId(null);
      setState({ kind: "sent" });
    } catch {
      setState({ kind: "failed" });
    }
  };

  const sendLabel =
    state.kind === "sending"
      ? words.sending
      : state.kind === "failed"
        ? words.retry
        : `${words.send} · ${count} · ${formatTaka(total)}`;

  const quantity = (item: MenuItem) => (
    <Quantity
      name={t(item.name)}
      addLabel={words.add}
      quantity={cart[item.id] ?? 0}
      onChange={(delta) => changeQuantity(item.id, delta)}
    />
  );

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
        <article className="detail">
          <button type="button" className="back" onClick={() => history.back()}>
            {words.back}
          </button>
          <h2>{t(openItem.name)}</h2>
          {servesLabel(openItem, language) && <p className="serves">{servesLabel(openItem, language)}</p>}
          {t(openItem.shortDescription) && <p className="short">{t(openItem.shortDescription)}</p>}
          {t(openItem.longDescription) && <p className="long">{t(openItem.longDescription)}</p>}
          {t(openItem.ingredients) && (
            <section>
              <h3>{words.ingredients}</h3>
              <p>{t(openItem.ingredients)}</p>
            </section>
          )}
          <div className="buy">
            <b>{formatTaka(openItem.pricePoisha)}</b>
            {quantity(openItem)}
          </div>
        </article>
      ) : (
        <>
          <nav className="chips" aria-label={words.categories}>
            {menu.categories.map((category) => (
              <a key={category.id} href={`#c-${category.id}`}>
                {t(category.name)}
              </a>
            ))}
          </nav>

          {menu.categories.map((category) => (
            <section key={category.id} id={`c-${category.id}`} className="category">
              <h2>{t(category.name)}</h2>

              {category.items.map((item) => (
                <div className="item" key={item.id} data-testid="menu-item">
                  <button type="button" className="open" onClick={() => openDetail(item.id)}>
                    <b>{t(item.name)}</b>
                    {t(item.shortDescription) && <span className="short">{t(item.shortDescription)}</span>}
                    <span className="meta">
                      {servesLabel(item, language) && <span>{servesLabel(item, language)}</span>}
                      <span className="price">{formatTaka(item.pricePoisha)}</span>
                    </span>
                  </button>
                  {quantity(item)}
                </div>
              ))}
            </section>
          ))}
        </>
      )}

      <div className="cartbar">
        <div className="inner">
          {state.kind === "sent" && <div className="status sent">{words.sent}</div>}
          {state.kind === "failed" && <div className="status failed">{words.failed}</div>}

          <button className="send" disabled={count === 0 || state.kind === "sending"} onClick={send}>
            {sendLabel}
          </button>
        </div>
      </div>
    </main>
  );
}

function Quantity({
  name,
  addLabel,
  quantity,
  onChange,
}: {
  name: string;
  addLabel: string;
  quantity: number;
  onChange: (delta: number) => void;
}) {
  return quantity ? (
    <span className="qty">
      <button aria-label={`Remove one ${name}`} onClick={() => onChange(-1)}>
        −
      </button>
      {quantity}
      <button aria-label={`Add one more ${name}`} onClick={() => onChange(1)}>
        +
      </button>
    </span>
  ) : (
    <button className="add" aria-label={`Add ${name}`} onClick={() => onChange(1)}>
      {addLabel}
    </button>
  );
}
