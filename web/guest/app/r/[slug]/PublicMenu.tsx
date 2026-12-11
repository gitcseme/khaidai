"use client";

import { useEffect, useState } from "react";
import { areaLabel, inLanguage, telLink, type Bilingual, type Language, type PublicRestaurant } from "@khaidai/api-client";
import { ItemDetail, MenuSections, type Filters } from "../../menu/MenuParts";
import { fill, LANGUAGE_KEY, WORDS } from "../../menu/words";

/**
 * A Restaurant's public page, opened from anywhere: its cover, logo, names in both languages, Area and address,
 * opening hours and a tap-to-call number, then the same Menu as at its Tables. From a distance nothing is sent to
 * the kitchen, so its Menu Items have no "+ Add".
 */
export function PublicMenu({ restaurant }: { restaurant: PublicRestaurant }) {
  const [language, setLanguage] = useState<Language>(restaurant.defaultLanguage);
  const [filters, setFilters] = useState<Filters>({ vegetarian: false, noBeef: false });
  const [openItemId, setOpenItemId] = useState<string | null>(null);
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

      {openItem ? (
        <ItemDetail key={openItem.id} item={openItem} language={language} words={words} />
      ) : (
        <MenuSections
          categories={restaurant.categories}
          language={language}
          words={words}
          filters={filters}
          onFilters={setFilters}
          onOpen={openDetail}
        />
      )}
    </main>
  );
}
