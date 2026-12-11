"use client";

import { useState, type ReactNode } from "react";
import {
  canOrder,
  formatTaka,
  inLanguage,
  MAX_NOTE_LENGTH,
  mostPicks,
  picked,
  servesLabel,
  spiceLabel,
  tagLabel,
  type Bilingual,
  type Language,
  type MenuCategory,
  type MenuItem,
  type OptionGroup,
} from "@khaidai/api-client";
import { digits, fill, toBanglaDigits, type Words } from "./words";

// The Menu as Guests read it, the same at a Table and from a distance on the Restaurant's public page.

/** What the Guest has asked to see: only Vegetarian Menu Items, only those without beef, or both. */
export type Filters = { vegetarian: boolean; noBeef: boolean };

export const fits = (item: MenuItem, filters: Filters) =>
  (!filters.vegetarian || item.tags.includes("Vegetarian")) && (!filters.noBeef || !item.tags.includes("ContainsBeef"));

/** Why a Menu Item can't be added now, "Sold out today" or "available from 7:00"; null when it can. */
export function whyNotOrderable(item: MenuItem, language: Language, words: Words): string | null {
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
export function Labels({ item, language, words }: { item: MenuItem; language: Language; words: Words }) {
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

/** The first letters of a name's first two words, "ML" for Mango Lassi; whole letters, Bangla ones too. */
const initials = (name: string) =>
  name
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((word) => Array.from(word)[0].toLocaleUpperCase())
    .join("");

/**
 * A Menu Item's thumbnail on its Menu row: its first photo, loaded only as it scrolls near, or else its initials on
 * its Category's colour. Either way it only shows what the row says in words, so screen readers skip it.
 */
export function Thumbnail({ item, name, colour }: { item: MenuItem; name: string; colour: string }) {
  const photo = item.photos[0];

  return photo ? (
    <img
      className="thumb"
      src={photo.thumbnailUrl}
      alt=""
      width={88}
      height={66}
      loading="lazy"
      decoding="async"
      data-testid="thumbnail"
    />
  ) : (
    <span className="thumb initials" style={{ background: colour }} aria-hidden="true" data-testid="initials">
      {initials(name)}
    </span>
  );
}

/** A Menu Item's photos on its detail page, swiped through one at a time; the browser does the swiping. */
export function Gallery({ item, name, language, words }: { item: MenuItem; name: string; language: Language; words: Words }) {
  if (item.photos.length === 0) {
    return null;
  }

  const count = digits(item.photos.length, language);

  return (
    <div className="gallery" role="region" aria-label={words.photos} tabIndex={0}>
      {item.photos.map((photo, i) => (
        <img
          key={photo.largeUrl}
          src={photo.largeUrl}
          alt={fill(words.photoOf, { item: name, n: digits(i + 1, language), count })}
          width={960}
          height={720}
          loading={i === 0 ? "eager" : "lazy"}
          decoding="async"
        />
      ))}
    </div>
  );
}

/**
 * A Menu Item's detail page: everything about it, its Option Groups to answer and a note to add. The price and
 * serves-N follow the picks, and it can't be added until every required group is answered. From a distance, with
 * no `onAdd`, it only shows the Menu Item: nothing is sent to the kitchen from there.
 */
export function ItemDetail({
  item,
  language,
  words,
  alreadyOrdered = 0,
  onAdd,
}: {
  item: MenuItem;
  language: Language;
  words: Words;
  /** How many of it the Table's Rounds hold already. */
  alreadyOrdered?: number;
  onAdd?: (optionIds: string[], note: string | null) => void;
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
      <Gallery item={item} name={t(item.name)} language={language} words={words} />
      <h2>{t(item.name)}</h2>
      <Labels item={item} language={language} words={words} />
      {whyNot && <p className="why-not">{whyNot}</p>}
      <p className="price">
        <b>{formatTaka(withPicks.unitPricePoisha)}</b>
        {serves && <span className="serves">{serves}</span>}
      </p>
      {alreadyOrdered > 0 && <p className="already">{fill(words.alreadyOrdered, { n: digits(alreadyOrdered, language) })}</p>}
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

      {onAdd && (
        <>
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
        </>
      )}
    </article>
  );
}
/**
 * The Menu's Categories with their Menu Items, under chips that jump to each Category and the Guest's filters; a
 * Category left with nothing that fits isn't shown. Tapping a row opens its detail page. At a Table, a row also
 * says who else picked it and has its "+ Add" control; from a distance it has neither.
 */
export function MenuSections({
  categories,
  language,
  words,
  filters,
  onFilters,
  onOpen,
  pickedBy = () => [],
  control,
}: {
  categories: MenuCategory[];
  language: Language;
  words: Words;
  filters: Filters;
  onFilters: (filters: Filters) => void;
  onOpen: (menuItemId: string) => void;
  /** Who else at the Table has this Menu Item in their Cart. */
  pickedBy?: (menuItemId: string) => string[];
  /** The row's control, such as "+ Add" or its quantity in the Cart. */
  control?: (item: MenuItem) => ReactNode;
}) {
  const t = (text: Bilingual) => inLanguage(text, language);
  const shown = categories
    .map((category) => ({ category, items: category.items.filter((item) => fits(item, filters)) }))
    .filter(({ items }) => items.length > 0);

  return (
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
            onClick={() => onFilters({ ...filters, [filter]: !filters[filter] })}
          >
            {words[filter]}
          </button>
        ))}
      </div>

      {shown.length === 0 && <p className="nothing">{words.nothingFits}</p>}

      {shown.map(({ category, items }) => (
        <section key={category.id} id={`c-${category.id}`} className="category">
          <h2>{t(category.name)}</h2>

          {items.map((item) => {
            const by = pickedBy(item.id);

            return (
              <div className={canOrder(item) ? "item" : "item greyed"} key={item.id} data-testid="menu-item">
                <button type="button" className="open" onClick={() => onOpen(item.id)}>
                  <Thumbnail item={item} name={t(item.name)} colour={category.colour} />
                  <span className="text">
                    <b>{t(item.name)}</b>
                    {t(item.shortDescription) && <span className="short">{t(item.shortDescription)}</span>}
                    <Labels item={item} language={language} words={words} />
                    {by.length > 0 && <span className="picked-by">👀 {fill(words.pickedThis, { guests: by.join(", ") })}</span>}
                    <span className="meta">
                      {servesLabel(item, language) && <span>{servesLabel(item, language)}</span>}
                      <span className="price">{formatTaka(item.pricePoisha)}</span>
                    </span>
                  </span>
                </button>
                {control?.(item)}
              </div>
            );
          })}
        </section>
      ))}
    </>
  );
}
