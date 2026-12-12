"use client";

import { useEffect, useState, type FormEvent } from "react";
import {
  choosePlan,
  getOpenedPlans,
  inLanguage,
  type ChosenPlan,
  type Language,
  type OpenedPlan,
} from "@khaidai/api-client";
import { money } from "../../menu/MenuParts";
import { digits, fill, type Words } from "../../menu/words";
import { Sheet } from "../../plan/PlanParts";

/**
 * "Choose Plan" at the Table, after the Table Code: the Plans this phone opened for the Restaurant, and one box for a
 * Plan Code or a Plan link from a friend's phone. Choosing only reads the Plan: it can be chosen again.
 */
export function ChoosePlanSheet({
  tableKey,
  opened: openedAlready,
  language,
  words,
  onChosen,
  onClose,
}: {
  tableKey: string;
  opened: OpenedPlan[] | null;
  language: Language;
  words: Words;
  onChosen: (chosen: ChosenPlan) => void;
  onClose: () => void;
}) {
  const [opened, setOpened] = useState(openedAlready);
  const [typed, setTyped] = useState("");
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);

  useEffect(() => {
    if (openedAlready === null) {
      void getOpenedPlans(tableKey).then((outcome) => setOpened(outcome.kind === "ok" ? outcome.value : []));
    }
  }, [tableKey, openedAlready]);

  const choose = async (plan: string) => {
    setBusy(true);
    setProblem(null);
    const outcome = await choosePlan(tableKey, plan);
    setBusy(false);

    if (outcome.kind === "ok") {
      onChosen(outcome.value);
    } else if (outcome.kind === "rejected" && outcome.status === 423) {
      setProblem(words.planCodeLockedOut);
    } else if (outcome.kind === "rejected" && outcome.status === 401 && outcome.triesLeft !== null) {
      setProblem(
        outcome.triesLeft === 1 ? words.wrongCodeOneLeft : fill(words.wrongCode, { n: digits(outcome.triesLeft, language) }),
      );
    } else if (outcome.kind === "unreachable") {
      setProblem(words.choosePlanFailed);
    } else {
      setProblem("message" in outcome && outcome.message ? outcome.message : words.choosePlanFailed);
    }
  };

  const submit = (e: FormEvent) => {
    e.preventDefault();
    void choose(typed);
  };

  const people = (n: number) => (n === 1 ? words.onePerson : fill(words.people, { n: digits(n, language) }));

  return (
    <Sheet label={words.choosePlan} onClose={onClose}>
      <h2>{words.choosePlan}</h2>
      <p>{words.choosePlanAbout}</p>

      {opened && opened.length > 0 && (
        <ul className="opened-plans">
          {opened.map((plan) => (
            <li key={plan.key}>
              <button type="button" className="opened-plan" disabled={busy} onClick={() => void choose(plan.key)}>
                {fill(words.openedPlan, {
                  plan: plan.name,
                  items: fill(words.items, { n: digits(plan.items, language) }),
                  people: people(plan.people),
                })}
              </button>
            </li>
          ))}
        </ul>
      )}

      <form className="plan-box" onSubmit={submit}>
        <input
          aria-label={words.planCodeOrLink}
          placeholder={words.planCodeOrLink}
          autoComplete="off"
          autoCapitalize="characters"
          required
          value={typed}
          onChange={(e) => setTyped(e.target.value)}
        />
        <button className="send" type="submit" disabled={busy || !typed.trim()}>
          {words.choose}
        </button>
      </form>

      {problem && (
        <p className="status failed" role="alert">
          {problem}
        </p>
      )}

      <button type="button" className="link" onClick={onClose}>
        {words.notNow}
      </button>
    </Sheet>
  );
}

/**
 * "What changed" since the chosen Plan was made: new prices, what can't be ordered now and lands disabled in the
 * Cart, and what is no longer on the Menu and was left out. `why` says why a line can't be ordered now.
 */
export function WhatChangedSheet({
  chosen,
  language,
  words,
  why,
  onClose,
}: {
  chosen: ChosenPlan;
  language: Language;
  words: Words;
  why: (reason: ChosenPlan["changes"]["notOrderable"][number]) => string;
  onClose: () => void;
}) {
  const t = (text: Parameters<typeof inLanguage>[0]) => inLanguage(text, language);
  const taka = (poisha: number) => money(poisha, language);
  const { prices, notOrderable, removed } = chosen.changes;

  return (
    <Sheet label={words.whatChanged} onClose={onClose}>
      <h2>{words.whatChanged}</h2>
      <p>{fill(words.whatChangedAbout, { plan: chosen.name })}</p>
      <ul className="what-changed">
        {prices.map((p, i) => (
          <li key={`price-${i}`}>
            {fill(words.priceChanged, { item: t(p.name), was: taka(p.wasPoisha), now: taka(p.nowPoisha) })}
          </li>
        ))}
        {notOrderable.map((u, i) => (
          <li key={`not-orderable-${i}`}>{fill(words.notOrderableLine, { item: t(u.name), why: why(u) })}</li>
        ))}
        {removed.map((r, i) => (
          <li key={`removed-${i}`}>
            {fill(r.because === "OptionsChanged" ? words.optionsChangedLine : words.removedLine, { item: t(r.name) })}
          </li>
        ))}
      </ul>
      <button type="button" className="send" onClick={onClose}>
        {words.ok}
      </button>
    </Sheet>
  );
}

/** Whether choosing the Plan changed anything the Guest should be told. */
export const anythingChanged = ({ changes }: ChosenPlan) =>
  changes.prices.length + changes.notOrderable.length + changes.removed.length > 0;
