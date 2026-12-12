"use client";

import { useState, type FormEvent, type ReactNode } from "react";
import {
  changePlanPicks,
  getPlan,
  inLanguage,
  MAX_NAME_LENGTH,
  MAX_PLAN_NAME_LENGTH,
  MAX_QUANTITY_PER_LINE,
  startPlan,
  type Bilingual,
  type Language,
  type Plan,
  type PlanLine,
  type PlanPick,
} from "@khaidai/api-client";
import { fill, type Words } from "../menu/words";

// What a Plan made from a distance shares between the Restaurant's public page, where it starts, and its own page.

/** Where a phone keeps the display name its Guest last gave, to offer it again. */
const NAME_KEY = "kd_name";

/** Where a phone keeps the Plan it last joined at each Restaurant, by slug, to offer a way back to it. */
const PLANS_KEY = "kd_plans";

export type RememberedPlan = { key: string; name: string };

export const lastName = () => (typeof localStorage === "undefined" ? "" : (localStorage.getItem(NAME_KEY) ?? ""));

export const rememberName = (name: string) => localStorage.setItem(NAME_KEY, name);

function rememberedPlans(): Record<string, RememberedPlan> {
  try {
    return JSON.parse(localStorage.getItem(PLANS_KEY) ?? "{}") as Record<string, RememberedPlan>;
  } catch {
    return {};
  }
}

/** The Plan this phone last joined at the Restaurant with this slug, if any. */
export const rememberedPlan = (slug: string): RememberedPlan | null => rememberedPlans()[slug] ?? null;

export const rememberPlan = (plan: Plan) =>
  localStorage.setItem(PLANS_KEY, JSON.stringify({ ...rememberedPlans(), [plan.restaurant.slug]: { key: plan.key, name: plan.name } }));

/** A date as the Guest reads it, in Bangladesh: "12 January". */
export const planDate = (at: string, language: Language) =>
  new Date(at).toLocaleDateString(language === "bn" ? "bn-BD" : "en-GB", {
    timeZone: "Asia/Dhaka",
    day: "numeric",
    month: "long",
  });

/** A sheet over the bottom of the screen, such as "Start a Plan". */
export function Sheet({ label, onClose, children }: { label: string; onClose: () => void; children: ReactNode }) {
  return (
    <div className="sheet-bg" onClick={(e) => e.target === e.currentTarget && onClose()}>
      <div className="sheet" role="dialog" aria-modal="true" aria-label={label}>
        {children}
      </div>
    </div>
  );
}

/**
 * "Start a Plan": the first "+ Plan" on a public page asks for the Plan's name, prefilled with the day and the
 * Restaurant, and the Guest's display name, then starts the Plan with that first pick and opens it, sharing it.
 */
export function StartPlanSheet({
  slug,
  restaurant,
  pick,
  itemName,
  language,
  words,
  onClose,
}: {
  slug: string;
  restaurant: Bilingual;
  pick: PlanPick;
  itemName: string;
  language: Language;
  words: Words;
  onClose: () => void;
}) {
  const [name, setName] = useState(() =>
    fill(words.planNameDefault, {
      day: new Date().toLocaleDateString(language === "bn" ? "bn-BD" : "en-GB", { timeZone: "Asia/Dhaka", weekday: "long" }),
      restaurant: inLanguage(restaurant, language),
    }),
  );
  const [me, setMe] = useState(lastName);
  const [starting, setStarting] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);

  const start = async (e: FormEvent) => {
    e.preventDefault();
    setStarting(true);
    setProblem(null);

    const started = await startPlan(slug, name.trim(), me.trim(), [pick]);
    if (started.kind !== "ok") {
      setStarting(false);
      setProblem(started.kind === "rejected" ? started.message : words.notSaved);
      return;
    }

    rememberName(me.trim());
    rememberPlan(started.value);
    location.assign(`/p/${encodeURIComponent(started.value.key)}?share=1`);
  };

  return (
    <Sheet label={words.startPlan} onClose={onClose}>
      <form className="plan-form" onSubmit={(e) => void start(e)}>
        <h2>{words.startPlan}</h2>
        <p className="muted">{words.startPlanAbout}</p>
        <label>
          {words.planName}
          <input value={name} maxLength={MAX_PLAN_NAME_LENGTH} required onChange={(e) => setName(e.target.value)} />
        </label>
        <label>
          {words.yourNameInPlan}
          <input value={me} maxLength={MAX_NAME_LENGTH} required onChange={(e) => setMe(e.target.value)} />
        </label>
        <button type="submit" className="send" disabled={starting || !name.trim() || !me.trim()}>
          {starting ? words.starting : fill(words.startPlanAndAdd, { item: itemName })}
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

/**
 * The share sheet: the Plan URL, its Plan Code shown large, and WhatsApp, Messenger and Copy link, saying until when
 * anyone with the link can add picks.
 */
export function ShareSheet({ plan, language, words, onClose }: { plan: Plan; language: Language; words: Words; onClose: () => void }) {
  const [copied, setCopied] = useState<boolean | null>(null);
  const url = `${location.origin}/p/${plan.key}`;
  const restaurant = inLanguage(plan.restaurant.name, language);
  const text = `${fill(words.shareText, { restaurant, plan: plan.name })} ${url}`;

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(url);
      setCopied(true);
    } catch {
      setCopied(false);
    }
  };

  return (
    <Sheet label={fill(words.sharePlan, { plan: plan.name })} onClose={onClose}>
      <div className="share">
        <h2>{fill(words.sharePlan, { plan: plan.name })}</h2>
        <p className="muted">{fill(words.anyoneCanAdd, { date: planDate(plan.availableUntil, language) })}</p>
        <p className="plan-url" data-testid="plan-url">
          {url}
        </p>
        <p className="muted">{fill(words.planCodeAbout, { restaurant })}</p>
        <p className="code-big" data-testid="plan-code">
          {plan.code}
        </p>
        <div className="share-row">
          <a className="whatsapp" href={`https://wa.me/?text=${encodeURIComponent(text)}`} target="_blank" rel="noreferrer">
            {words.whatsApp}
          </a>
          <a className="messenger" href={`fb-messenger://share/?link=${encodeURIComponent(url)}`}>
            {words.messenger}
          </a>
        </div>
        <button type="button" className="ghost" onClick={() => void copy()}>
          {words.copyLink}
        </button>
        {copied !== null && (
          <p className={copied ? "status sent" : "status failed"} role="status">
            {copied ? words.linkCopied : words.linkNotCopied}
          </p>
        )}
        <button type="button" className="ghost" onClick={onClose}>
          {words.close}
        </button>
      </div>
    </Sheet>
  );
}

/** This phone's picks as a Plan line list gives them. */
export const picksOf = (lines: PlanLine[]): PlanPick[] =>
  lines.map((l) => ({ menuItemId: l.menuItemId, quantity: l.quantity, optionIds: l.optionIds }));

/**
 * The picks with `delta` more (or fewer) of this Menu Item with these Options: the same Menu Item and Options add
 * up on one line, up to the most a line holds, and a line at 0 goes.
 */
export function withPick(picks: PlanPick[], menuItemId: string, optionIds: readonly string[], delta: number): PlanPick[] {
  const same = (p: PlanPick) =>
    p.menuItemId === menuItemId && p.optionIds.length === optionIds.length && p.optionIds.every((id) => optionIds.includes(id));
  const next = picks.map((p) => (same(p) ? { ...p, quantity: Math.min(p.quantity + delta, MAX_QUANTITY_PER_LINE) } : p));
  if (!picks.some(same) && delta > 0) {
    next.push({ menuItemId, quantity: Math.min(delta, MAX_QUANTITY_PER_LINE), optionIds: [...optionIds] });
  }

  return next.filter((p) => p.quantity > 0);
}

/**
 * "+ Plan" on the public page of a Restaurant where this phone is in a Plan already adds the pick to that Plan and
 * opens it. False when that Plan is gone, or this phone is no longer in it: then a new one is started instead.
 */
export async function addToPlan(remembered: RememberedPlan, pick: PlanPick): Promise<boolean> {
  const plan = await getPlan(remembered.key);
  const mine = plan.kind === "ok" ? plan.value.people.find((p) => p.mine) : undefined;
  if (!mine) {
    return false;
  }

  const saved = await changePlanPicks(remembered.key, withPick(picksOf(mine.lines), pick.menuItemId, pick.optionIds, pick.quantity));
  if (saved.kind !== "ok") {
    return false;
  }

  location.assign(`/p/${encodeURIComponent(remembered.key)}`);
  return true;
}
