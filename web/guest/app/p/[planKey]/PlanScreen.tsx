"use client";

import { useCallback, useEffect, useRef, useState, type FormEvent } from "react";
import {
  changePlanPicks,
  deviceTokenHeaders,
  getPlan,
  openPlan,
  inLanguage,
  joinPlan,
  LIVE_HUB_PATH,
  MAX_NAME_LENGTH,
  MAX_PLAN_PEOPLE,
  MAX_QUANTITY_PER_LINE,
  mirrorDeviceToken,
  type Bilingual,
  type Language,
  type MenuItem,
  type Plan,
  type PlanPerson,
  type PlanPick,
  type PublicRestaurant,
} from "@khaidai/api-client";
import { billSums, ItemDetail, MenuSections, money, Quantity, type Filters } from "../../menu/MenuParts";
import { digits, fill, LANGUAGE_KEY, WORDS, type Words } from "../../menu/words";
import {
  lastName,
  picksOf,
  planDate,
  rememberName,
  rememberPlan,
  ShareSheet,
  Sheet,
  withPick,
} from "../../plan/PlanParts";

type Tab = "menu" | "plan";

/** How many items a Plan's people have picked, every quantity counted. */
const itemCount = (people: PlanPerson[]) => people.flatMap((p) => p.lines).reduce((n, l) => n + l.quantity, 0);

/**
 * A Plan opened by its link: Menu · Plan tabs over the Restaurant's Menu, where "+ Plan" picks, and the Plan, one
 * section per person (this phone's first) under one Estimated Bill. A phone not in the Plan joins it first, under a
 * display name. Changes save themselves, and every phone on the Plan sees them live.
 */
export function PlanScreen({ initialPlan, restaurant }: { initialPlan: Plan; restaurant: PublicRestaurant }) {
  const [language, setLanguage] = useState<Language>(restaurant.defaultLanguage);
  const [plan, setPlan] = useState(initialPlan);
  const [loaded, setLoaded] = useState(false);
  const [gone, setGone] = useState(false);
  const [tab, setTab] = useState<Tab>("plan");
  const [filters, setFilters] = useState<Filters>({ vegetarian: false, noBeef: false });
  const [openItemId, setOpenItemId] = useState<string | null>(null);
  const [sharing, setSharing] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);
  const words = WORDS[language];
  const t = (text: Bilingual) => inLanguage(text, language);
  const key = initialPlan.key;

  const items = new Map(restaurant.categories.flatMap((c) => c.items).map((item) => [item.id, item]));
  const openItem = (openItemId && items.get(openItemId)) || null;
  const mine = plan.people.find((p) => p.mine) ?? null;
  const myPicks = picksOf(mine?.lines ?? []);

  // Picks this phone changed that are still being saved, and the saves, one after another.
  const unsaved = useRef<PlanPick[] | null>(null);
  const saving = useRef(Promise.resolve());

  const reload = useCallback(async (opening = false) => {
    const outcome = await (opening ? openPlan(key) : getPlan(key));
    if (outcome.kind === "ok") {
      // While this phone's own picks are still being saved, their answer shows them; this read may be older.
      if (unsaved.current === null) {
        setPlan(outcome.value);
      }
      setLoaded(true);
      if (outcome.value.me !== null) {
        rememberPlan(outcome.value);
      }
    } else if (outcome.kind === "notFound") {
      setGone(true);
    }
  }, [key]);

  // The server rendered the Plan without knowing the phone: read it again as this phone, to learn whether it has
  // joined; opening it this way, the phone remembers it for "Choose Plan" at the Table. Starting a Plan lands here
  // with ?share=1, to share it at once.
  useEffect(() => {
    const chosenLanguage = localStorage.getItem(LANGUAGE_KEY);
    if (chosenLanguage === "en" || chosenLanguage === "bn") {
      setLanguage(chosenLanguage);
    }

    if (new URLSearchParams(location.search).has("share")) {
      setSharing(true);
      history.replaceState(null, "", location.pathname);
    }

    void mirrorDeviceToken().then(() => reload(true));
  }, [reload]);

  // Live updates: the hub only says the Plan changed; the phone reloads it, also on every (re)connect. The live
  // client loads after the first screen, so it never weighs on it.
  useEffect(() => {
    if (!loaded) {
      return;
    }

    let disposed = false;
    let stop = () => {};

    void import("@microsoft/signalr").then(({ HubConnectionBuilder, HubConnectionState }) => {
      if (disposed) {
        return;
      }

      const hub = new HubConnectionBuilder()
        .withUrl(LIVE_HUB_PATH, { headers: deviceTokenHeaders() })
        .withAutomaticReconnect()
        .build();

      const watch = async () => {
        await hub.invoke("WatchPlan", key);
        if (!disposed) {
          void reload();
        }
      };

      hub.on("changed", () => !disposed && void reload());
      hub.onreconnected(() => void watch().catch(() => {}));
      hub.start().then(watch).catch(() => {});

      stop = () => {
        if (hub.state !== HubConnectionState.Disconnected) {
          void hub.stop();
        }
      };
    });

    return () => {
      disposed = true;
      stop();
    };
  }, [loaded, key, reload]);

  // A Menu Item's detail page is a step in the phone's history, so Back returns to the Menu.
  useEffect(() => {
    const onBack = () => setOpenItemId(new URLSearchParams(location.search).get("item"));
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

  const showTab = (next: Tab) => {
    if (openItemId) {
      history.back();
    }
    setTab(next);
    scrollTo(0, 0);
  };

  /**
   * Changes this phone's picks and saves them. Saves go one after another, each building on the picks the last
   * change left, so quick taps all count; the Plan shows the answer once the last save is in. The last change wins.
   */
  const changePicks = (edit: (picks: PlanPick[]) => PlanPick[]) => {
    const picks = edit(unsaved.current ?? myPicks);
    unsaved.current = picks;
    setProblem(null);

    saving.current = saving.current.then(async () => {
      const outcome = await changePlanPicks(key, picks);
      if (unsaved.current !== picks) {
        return; // a later change is on its way, and its answer shows
      }

      unsaved.current = null;
      if (outcome.kind === "ok") {
        setPlan(outcome.value);
      } else {
        setProblem(outcome.kind === "rejected" ? outcome.message : words.notSaved);
        void reload();
      }
    });
  };

  /** Adds to (or takes from) this phone's line of this Menu Item with these Options; at 0 the line goes. */
  const change = (menuItemId: string, optionIds: readonly string[], delta: number) =>
    changePicks((picks) => withPick(picks, menuItemId, optionIds, delta));

  /** "Copy all to mine": another person's picks add up on this phone's. */
  const copyAll = (person: PlanPerson) =>
    changePicks((picks) =>
      person.lines
        .filter((l) => l.onMenu)
        .reduce((all, line) => withPick(all, line.menuItemId, line.optionIds, line.quantity), picks),
    );

  /** Who else in the Plan picked this Menu Item. */
  const pickedBy = (menuItemId: string) =>
    plan.people.filter((p) => !p.mine && p.lines.some((l) => l.menuItemId === menuItemId)).map((p) => p.name);

  /** A Menu row's control: a plain Menu Item is picked in place; one with Option Groups opens to ask them. */
  const rowControl = (item: MenuItem) => {
    const name = t(item.name);
    if (item.optionGroups.length > 0) {
      return (
        <button className="add plan" aria-label={`Plan ${name}`} onClick={() => openDetail(item.id)}>
          {words.plan}
        </button>
      );
    }

    return (
      <Quantity
        addLabel={words.plan}
        labels={{ add: `Plan ${name}`, more: `Add one more ${name}`, less: `Remove one ${name}` }}
        quantity={myPicks.find((p) => p.menuItemId === item.id && p.optionIds.length === 0)?.quantity ?? 0}
        max={MAX_QUANTITY_PER_LINE}
        onChange={(delta) => change(item.id, [], delta)}
      />
    );
  };

  if (gone) {
    return (
      <main className="gone">
        <h1>{words.planGone}</h1>
        <p>{words.planGoneAbout}</p>
      </main>
    );
  }

  const count = itemCount(plan.people);

  return (
    <main lang={language} className="plan-screen">
      <header className="top">
        <div>
          <h1>{plan.name}</h1>
          <p>
            <a href={`/r/${encodeURIComponent(plan.restaurant.slug)}`}>{t(plan.restaurant.name)}</a>
          </p>
        </div>
        <button type="button" className="lang" lang={language === "en" ? "bn" : "en"} onClick={switchLanguage}>
          {words.switchTo}
        </button>
      </header>

      <p className="distance" role="note">
        {words.fromADistance}
      </p>

      {tab === "plan" ? (
        <PlanTab
          plan={plan}
          language={language}
          words={words}
          onShare={() => setSharing(true)}
          onChange={change}
          onCopyAll={copyAll}
        />
      ) : openItem ? (
        <ItemDetail
          key={openItem.id}
          item={openItem}
          language={language}
          words={words}
          forPlan
          onAdd={(optionIds) => {
            change(openItem.id, optionIds, 1);
            history.back();
          }}
        />
      ) : (
        <MenuSections
          categories={restaurant.categories}
          language={language}
          words={words}
          filters={filters}
          onFilters={setFilters}
          onOpen={openDetail}
          pickedBy={pickedBy}
          control={mine ? rowControl : undefined}
        />
      )}

      <div className="cartbar">
        <div className="inner">
          {problem && (
            <div className="status failed" role="alert">
              {problem}
            </div>
          )}
          {tab === "menu" && count > 0 && (
            <button type="button" className="send plan" onClick={() => showTab("plan")}>
              {fill(words.planBar, { items: digits(count, language), people: digits(plan.people.length, language) })}
            </button>
          )}
          <nav className="tabs" role="tablist" aria-label={words.planTabs}>
            {(["menu", "plan"] as const).map((name) => (
              <button key={name} type="button" role="tab" aria-selected={tab === name} onClick={() => showTab(name)}>
                {name === "menu" ? words.menuTab : `${words.planTab} · ${digits(count, language)}`}
              </button>
            ))}
          </nav>
        </div>
      </div>

      {loaded && plan.me === null && (
        <JoinSheet
          plan={plan}
          language={language}
          words={words}
          onJoined={(joined) => {
            setPlan(joined);
            setTab("plan");
          }}
        />
      )}

      {sharing && plan.me !== null && (
        <ShareSheet plan={plan} language={language} words={words} onClose={() => setSharing(false)} />
      )}
    </main>
  );
}

/**
 * The Plan tab: its name, Restaurant, people and Plan Code, until when it lasts, then one section per person, this
 * phone's first, each with its lines at today's prices and its plain total, and the Estimated Bill for the whole Plan.
 */
function PlanTab({
  plan,
  language,
  words,
  onShare,
  onChange,
  onCopyAll,
}: {
  plan: Plan;
  language: Language;
  words: Words;
  onShare: () => void;
  onChange: (menuItemId: string, optionIds: readonly string[], delta: number) => void;
  onCopyAll: (person: PlanPerson) => void;
}) {
  const t = (text: Bilingual) => inLanguage(text, language);
  const people =
    plan.people.length === 1 ? words.onePerson : fill(words.people, { n: digits(plan.people.length, language) });
  const sums = billSums(plan.estimatedBill, language, words, words.estimatedTotal);

  return (
    <section className="tab-page" aria-label={words.planTab}>
      <div className="plan-head">
        <div className="head">
          <div>
            <h2>{plan.name}</h2>
            <p className="muted">
              {t(plan.restaurant.name)} · {people}
            </p>
          </div>
          {plan.me !== null && (
            <button type="button" className="add" onClick={onShare}>
              {words.share}
            </button>
          )}
        </div>
        <p className="muted">
          {fill(words.availableUntil, { date: planDate(plan.availableUntil, language) })} ·{" "}
          {fill(words.planCode, { code: plan.code })}
        </p>
      </div>

      {plan.people.map((person) => {
        const count = person.lines.reduce((n, l) => n + l.quantity, 0);
        const name = person.mine ? words.you : person.name;

        return (
          <div key={person.id} className="card" data-testid="plan-person">
            <div className="head">
              <b>
                {name}{" "}
                <small className="muted">
                  · {count === 1 ? words.oneItem : fill(words.items, { n: digits(count, language) })} ·{" "}
                  {money(person.totalPoisha, language)}
                </small>
              </b>
              {!person.mine && plan.me !== null && person.lines.length > 0 && (
                <button type="button" className="add" onClick={() => onCopyAll(person)}>
                  {words.copyAllToMine}
                </button>
              )}
            </div>

            {person.lines.length === 0 && (
              <p className="muted">{person.mine ? words.nothingPicked : words.stillChoosing}</p>
            )}

            {person.lines.map((line, index) => {
              const which = t(line.name);

              return (
                <div key={index} className="line" data-testid="plan-line">
                  <div>
                    <span>
                      {digits(line.quantity, language)}× {which}
                    </span>
                    {line.options.length > 0 && <small>{line.options.map(t).join(" · ")}</small>}
                    <small>{line.onMenu ? money(line.totalPoisha, language) : words.notOnMenu}</small>
                  </div>
                  {person.mine ? (
                    <Quantity
                      addLabel={words.plan}
                      labels={{ add: `${which}: one more`, more: `${which}: one more`, less: `${which}: one less` }}
                      quantity={line.quantity}
                      max={MAX_QUANTITY_PER_LINE}
                      onChange={(delta) => onChange(line.menuItemId, line.optionIds, delta)}
                    />
                  ) : (
                    plan.me !== null &&
                    line.onMenu && (
                      <button
                        type="button"
                        className="add"
                        aria-label={`Me too: ${which} (${person.name})`}
                        onClick={() => onChange(line.menuItemId, line.optionIds, 1)}
                      >
                        {words.meToo}
                      </button>
                    )
                  )}
                </div>
              );
            })}
          </div>
        );
      })}

      <div className="card estimate" data-testid="estimated-bill">
        <div className="head">
          <b>🧾 {words.estimatedBill}</b>
          <small className="muted">{words.todaysPrices}</small>
        </div>
        <div className="bill-sums">
          {sums.map((sum) => (
            <div key={sum.label} className={sum.className ? `row ${sum.className}` : "row"} data-testid="bill-sum">
              <span>{sum.label}</span>
              <span>{sum.poisha < 0 ? `−${money(-sum.poisha, language)}` : money(sum.poisha, language)}</span>
            </div>
          ))}
        </div>
        <p className="muted">{words.estimateNote}</p>
      </div>
    </section>
  );
}

/**
 * "Join <Plan name>": a phone that opened the Plan's link sees who is already picking, gives its display name, and
 * lands on the Plan tab.
 */
function JoinSheet({
  plan,
  language,
  words,
  onJoined,
}: {
  plan: Plan;
  language: Language;
  words: Words;
  onJoined: (plan: Plan) => void;
}) {
  const [name, setName] = useState(lastName);
  const [joining, setJoining] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);
  const names = plan.people.map((p) => p.name).join(", ");

  const join = async (e: FormEvent) => {
    e.preventDefault();
    setJoining(true);
    setProblem(null);
    const outcome = await joinPlan(plan.key, name.trim());
    setJoining(false);

    if (outcome.kind === "ok") {
      rememberName(name.trim());
      rememberPlan(outcome.value);
      onJoined(outcome.value);
    } else if (outcome.kind === "rejected" && outcome.limit === "PeoplePerPlan") {
      setProblem(fill(words.planFull, { n: digits(MAX_PLAN_PEOPLE, language) }));
    } else {
      setProblem(outcome.kind === "rejected" ? outcome.message : words.notSaved);
    }
  };

  const title = fill(words.joinPlan, { plan: plan.name });

  return (
    <Sheet label={title} onClose={() => {}}>
      <form className="plan-form" onSubmit={(e) => void join(e)}>
        <h2>{title}</h2>
        {plan.people.length > 0 && (
          <p className="muted">
            {fill(plan.people.length === 1 ? words.isPicking : words.arePicking, {
              people: names,
              restaurant: inLanguage(plan.restaurant.name, language),
            })}
          </p>
        )}
        <label>
          {words.nameLabel}
          <input value={name} maxLength={MAX_NAME_LENGTH} required onChange={(e) => setName(e.target.value)} />
        </label>
        <button type="submit" className="send" disabled={joining || !name.trim()}>
          {joining ? words.joiningPlan : words.joinButton}
        </button>
        {problem && (
          <p className="status failed" role="alert">
            {problem}
          </p>
        )}
      </form>
    </Sheet>
  );
}
