"use client";

import { useEffect, useState } from "react";
import {
  areaLabel,
  inLanguage,
  telLink,
  type Bilingual,
  type Language,
  type MenuItem,
  type PlanPick,
  type PublicRestaurant,
} from "@khaidai/api-client";
import { ItemDetail, MenuSections, type Filters } from "../../menu/MenuParts";
import { fill, LANGUAGE_KEY, WORDS } from "../../menu/words";
import { addToPlan, rememberedPlan, StartPlanSheet, type RememberedPlan } from "../../plan/PlanParts";

/**
 * A Restaurant's public page, opened from anywhere: its cover, logo, names in both languages, Area and address,
 * opening hours and a tap-to-call number, then the same Menu as at its Tables. From a distance nothing is sent to
 * the kitchen: its Menu Items have "+ Plan" instead of "+ Add", and the first one starts a Plan to share.
 */
export function PublicMenu({ restaurant }: { restaurant: PublicRestaurant }) {
  const [language, setLanguage] = useState<Language>(restaurant.defaultLanguage);
  const [filters, setFilters] = useState<Filters>({ vegetarian: false, noBeef: false });
  const [openItemId, setOpenItemId] = useState<string | null>(null);
  const [starting, setStarting] = useState<{ pick: PlanPick; item: MenuItem } | null>(null);
  const [myPlan, setMyPlan] = useState<RememberedPlan | null>(null);
  const words = WORDS[language];
  const t = (text: Bilingual) => inLanguage(text, language);

  const items = new Map(restaurant.categories.flatMap((c) => c.items).map((item) => [item.id, item]));
  const openItem = (openItemId && items.get(openItemId)) || null;

  // After the first render, so the server's HTML (in the Restaurant's default language) matches.
  useEffect(() => {
    const chosenLanguage = localStorage.getItem(LANGUAGE_KEY);
    if (chosenLanguage === "en" || chosenLanguage === "bn") {
      setLanguage(chosenLanguage);
    }
    setMyPlan(rememberedPlan(restaurant.slug));
  }, [restaurant.slug]);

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

  /**
   * Picks a dish for a Plan: into the Plan this phone is in at the Restaurant, if any; otherwise the first "+ Plan"
   * starts one.
   */
  const plan = async (pick: PlanPick, item: MenuItem) => {
    if (!myPlan || !(await addToPlan(myPlan, pick))) {
      setStarting({ pick, item });
    }
  };

  /** "+ Plan" on a row: a plain Menu Item is planned at once; one with Option Groups opens to ask them first. */
  const planControl = (item: MenuItem) => (
    <button
      className="add plan"
      aria-label={`Plan ${t(item.name)}`}
      onClick={() =>
        item.optionGroups.length > 0
          ? openDetail(item.id)
          : plan({ menuItemId: item.id, quantity: 1, optionIds: [] }, item)
      }
    >
      {words.plan}
    </button>
  );

  // Its other name: the Guest reads the page in one language, and finds the Restaurant by either.
  const otherName = language === "en" ? restaurant.name.bn : restaurant.name.en;

  return (
    <main lang={language} className="public">
      {!openItem && restaurant.coverUrl && (
        <img className="cover" src={restaurant.coverUrl} alt="" width={640} height={336} fetchPriority="high" />
      )}

      <header className="top profile">
        {restaurant.logoUrl && <img className="logo" src={restaurant.logoUrl} alt="" width={56} height={56} />}
        <div>
          <h1>{t(restaurant.name)}</h1>
          <p lang={language === "en" ? "bn" : "en"}>{otherName}</p>
        </div>
        <button type="button" className="lang" lang={language === "en" ? "bn" : "en"} onClick={switchLanguage}>
          {words.switchTo}
        </button>

        {!openItem && (
          <dl className="about">
            {(restaurant.area || restaurant.address) && (
              <div>
                <dt className="sr-only">{words.address}</dt>
                <dd>
                  {[restaurant.area && areaLabel(restaurant.area, language), restaurant.address].filter(Boolean).join(" · ")}
                </dd>
              </div>
            )}
            {restaurant.openingHours && (
              <div>
                <dt>{words.openingHours}</dt>
                <dd>{restaurant.openingHours}</dd>
              </div>
            )}
          </dl>
        )}
        {!openItem && restaurant.phone && (
          <a className="call" href={telLink(restaurant.phone)}>
            <span aria-hidden="true">📞</span> {fill(words.call, { phone: restaurant.phone })}
          </a>
        )}
      </header>

      <p className="distance" role="note">
        {words.fromADistance}
      </p>

      {myPlan && !openItem && (
        <a className="my-plan" href={`/p/${encodeURIComponent(myPlan.key)}`}>
          {fill(words.yourPlan, { plan: myPlan.name })}
        </a>
      )}

      {openItem ? (
        <ItemDetail
          key={openItem.id}
          item={openItem}
          language={language}
          words={words}
          forPlan
          onAdd={(optionIds) => plan({ menuItemId: openItem.id, quantity: 1, optionIds }, openItem)}
        />
      ) : (
        <MenuSections
          categories={restaurant.categories}
          language={language}
          words={words}
          filters={filters}
          onFilters={setFilters}
          onOpen={openDetail}
          control={planControl}
        />
      )}

      {starting && (
        <StartPlanSheet
          slug={restaurant.slug}
          restaurant={restaurant.name}
          pick={starting.pick}
          itemName={t(starting.item.name)}
          language={language}
          words={words}
          onClose={() => setStarting(null)}
        />
      )}
    </main>
  );
}
