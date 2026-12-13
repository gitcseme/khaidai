"use client";

import { useEffect, useRef, useState, type ReactNode } from "react";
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
  type MenuVideo,
  type OptionGroup,
} from "@khaidai/api-client";
import { digits, fill, toBanglaDigits, type Words } from "./words";

// The Menu as Guests read it, the same at a Table and from a distance on the Restaurant's public page.

/** What the Guest has asked to see: only Vegetarian Menu Items, only those without beef, or both. */
export type Filters = { vegetarian: boolean; noBeef: boolean };

export const fits = (item: MenuItem, filters: Filters) =>
  (!filters.vegetarian || item.tags.includes("Vegetarian")) && (!filters.noBeef || !item.tags.includes("ContainsBeef"));

/** Why a Menu Item can't be added now, "Sold out today" or "available from 7:00"; null when it can. */
export function whyNotOrderable(
  item: Pick<MenuItem, "soldOut" | "availableFrom">,
  language: Language,
  words: Words,
): string | null {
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
  if (!item.popular && !item.recommended && item.tags.length === 0 && spice === null) {
    return null;
  }

  return (
    <span className={item.soldOut ? "labels sold-out" : "labels"}>
      {item.popular && <span className="badge">🔥 {words.popular}</span>}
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
 * its Category's colour. Either way it only shows what the row says in words, so screen readers skip it. A ▶ on it
 * says the Menu Item has a video, which screen readers do read.
 */
export function Thumbnail({ item, name, colour, words }: { item: MenuItem; name: string; colour: string; words: Words }) {
  const photo = item.photos[0];

  return (
    <span className="thumb-box">
      {photo ? (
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
      )}
      {item.video && (
        <span className="has-video" role="img" aria-label={words.hasVideo}>
          ▶
        </span>
      )}
    </span>
  );
}

/** A length as a video player shows it: "0:12". */
const videoLength = (seconds: number, language: Language) => {
  const whole = Math.round(seconds);
  return digits(Math.floor(whole / 60), language) + ":" + digits(whole % 60, language).padStart(2, language === "bn" ? "০" : "0");
};

/** Roughly how much a Guest downloads: "850 KB", "1.4 MB". */
const roughSize = (bytes: number, language: Language) =>
  bytes < 1_000_000
    ? `${digits(Math.max(1, Math.round(bytes / 1000)), language)} KB`
    : `${language === "bn" ? toBanglaDigits((bytes / 1_000_000).toFixed(1)) : (bytes / 1_000_000).toFixed(1)} MB`;

/**
 * Whether this phone says it is on a fast connection, with data saving off: then a video plays in its larger size.
 * Phones that don't say get the smaller one, kind to mobile data.
 */
function onFastConnection() {
  const connection = (navigator as Navigator & { connection?: { effectiveType?: string; saveData?: boolean } }).connection;
  return connection?.effectiveType === "4g" && !connection.saveData;
}

/**
 * A Menu Item's video, first in its gallery. It never plays or downloads by itself: its poster shows how long it is
 * and about how much it costs to watch, and it starts, muted, only when the Guest taps. The smaller size is the
 * default; a phone on a fast connection plays the larger.
 */
function GalleryVideo({ video, name, language, words }: { video: MenuVideo; name: string; language: Language; words: Words }) {
  const player = useRef<HTMLVideoElement>(null);
  const [started, setStarted] = useState(false);
  const [file, setFile] = useState(video.small);

  // Read after the page appears, since the server can't know the phone's connection.
  useEffect(() => setFile(onFastConnection() ? video.large : video.small), [video]);

  const play = () => {
    const element = player.current;
    if (!element) {
      return;
    }

    // React sets `muted` as a property only after the first render, so set it here too before playing.
    element.muted = true;
    setStarted(true);
    void element.play();
  };

  return (
    <div className="gallery-video">
      <video
        ref={player}
        src={file.url}
        poster={video.posterUrl}
        width={file.width}
        height={file.height}
        preload="none"
        muted
        playsInline
        controls={started}
        aria-label={fill(words.videoOf, { item: name })}
      />
      {!started && (
        <button
          type="button"
          className="play"
          onClick={play}
          aria-label={fill(words.playVideo, { length: videoLength(video.seconds, language), size: roughSize(file.bytes, language) })}
        >
          <span className="triangle">▶</span>
          <span className="about">
            {videoLength(video.seconds, language)} · ~{roughSize(file.bytes, language)}
          </span>
        </button>
      )}
    </div>
  );
}

/**
 * A Menu Item's video and photos on its detail page, swiped through one at a time; the browser does the swiping.
 * The video comes first.
 */
export function Gallery({ item, name, language, words }: { item: MenuItem; name: string; language: Language; words: Words }) {
  if (item.photos.length === 0 && !item.video) {
    return null;
  }

  const count = digits(item.photos.length, language);

  return (
    <div className="gallery" role="region" aria-label={item.video ? words.videoAndPhotos : words.photos} tabIndex={0}>
      {item.video && <GalleryVideo video={item.video} name={name} language={language} words={words} />}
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
 * serves-N follow the picks, and it can't be added until every required group is answered. For a Plan (`forPlan`),
 * it has no note and can be added whenever: a Plan is for the day of the visit. From a distance with no Plan, with
 * no `onAdd`, it only shows the Menu Item: nothing is sent to the kitchen from there.
 */
export function ItemDetail({
  item,
  language,
  words,
  alreadyOrdered = 0,
  onAdd,
  forPlan = false,
}: {
  item: MenuItem;
  language: Language;
  words: Words;
  /** How many of it the Table's Rounds hold already. */
  alreadyOrdered?: number;
  onAdd?: (optionIds: string[], note: string | null) => void;
  /** Adds it to a Plan: no note, and Sold Out or outside its Serving Hours, it can still be added. */
  forPlan?: boolean;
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
          {!forPlan && (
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
          )}

          <button
            type="button"
            className="send"
            disabled={!withPicks.complete || (!forPlan && whyNot !== null)}
            onClick={() => onAdd(withPicks.options.map((o) => o.id), forPlan ? null : note.trim() || null)}
          >
            {forPlan ? words.addToPlan : words.addToCart} · {formatTaka(withPicks.unitPricePoisha)}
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

  // The Popular chip's list: the Popular Menu Items, then the Recommended ones that aren't Popular, each in Menu order.
  const all = shown.flatMap(({ category, items }) => items.map((item) => ({ category, item })));
  const highlighted = [
    ...all.filter(({ item }) => item.popular),
    ...all.filter(({ item }) => item.recommended && !item.popular),
  ];

  const row = (item: MenuItem, category: MenuCategory, testId: string) => {
    const by = pickedBy(item.id);

    return (
      <div className={canOrder(item) ? "item" : "item greyed"} key={item.id} data-testid={testId}>
        <button type="button" className="open" onClick={() => onOpen(item.id)}>
          <Thumbnail item={item} name={t(item.name)} colour={category.colour} words={words} />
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
  };

  return (
    <>
      <nav className="chips" aria-label={words.categories}>
        {highlighted.length > 0 && <a href="#c-popular">🔥 {words.popular}</a>}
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

      {highlighted.length > 0 && (
        <section id="c-popular" className="category" aria-labelledby="h-popular">
          <h2 id="h-popular">🔥 {words.popular}</h2>
          {highlighted.map(({ category, item }) => row(item, category, "popular-item"))}
        </section>
      )}

      {shown.map(({ category, items }) => (
        <section key={category.id} id={`c-${category.id}`} className="category">
          <h2>{t(category.name)}</h2>

          {items.map((item) => row(item, category, "menu-item"))}
        </section>
      ))}
    </>
  );
}

/** Taka as the Guest reads it: Bangla digits in Bangla. */
export const money = (poisha: number, language: Language) =>
  language === "bn" ? toBanglaDigits(formatTaka(poisha)) : formatTaka(poisha);

/** An amount that may be taken off, such as a Discount: "−৳50", with the minus before the taka sign. */
export const signedMoney = (poisha: number, language: Language) =>
  poisha < 0 ? `−${money(-poisha, language)}` : money(poisha, language);

/** The sums of a Bill, or of a Plan's Estimated Bill, which never has a Discount. */
export type BillSumsOf = {
  subtotalPoisha: number;
  discountPoisha?: number;
  serviceChargePercent: number;
  serviceChargePoisha: number;
  vatPercent: number;
  pricesIncludeVat: boolean;
  vatPoisha: number;
  roundingPoisha: number;
  totalPoisha: number;
};

/**
 * A Bill's sums, top to bottom: subtotal, any Discount (with its reason), service charge, VAT, rounding and the
 * total, under `totalLabel` if given. A Discount and the rounding are taken off, so they are below 0.
 */
export function billSums(bill: BillSumsOf, language: Language, words: Words, totalLabel = words.total) {
  const percent = (n: number) => digits(n, language);
  const sums: { label: string; poisha: number; className?: string }[] = [
    { label: words.subtotal, poisha: bill.subtotalPoisha },
  ];
  if (bill.discountPoisha) {
    sums.push({ label: words.discount, poisha: -bill.discountPoisha });
  }

  sums.push(
    { label: fill(words.serviceCharge, { n: percent(bill.serviceChargePercent) }), poisha: bill.serviceChargePoisha },
    {
      label: fill(bill.pricesIncludeVat ? words.vatIncluded : words.vat, { n: percent(bill.vatPercent) }),
      poisha: bill.vatPoisha,
    },
    { label: words.rounding, poisha: bill.roundingPoisha },
    { label: totalLabel, poisha: bill.totalPoisha, className: "total" },
  );

  return sums;
}

/** A quantity's − and + controls, or, at none, the button that adds the first. */
export function Quantity({
  addLabel,
  labels,
  quantity,
  max,
  onChange,
}: {
  addLabel: string;
  /** What a screen reader says for each button; tests find them by these. */
  labels: { add: string; more: string; less: string };
  quantity: number;
  /** The most it goes up to, if there is a most. */
  max?: number;
  onChange: (delta: number) => void;
}) {
  return quantity ? (
    <span className="qty">
      <button aria-label={labels.less} onClick={() => onChange(-1)}>
        −
      </button>
      {quantity}
      <button aria-label={labels.more} disabled={max !== undefined && quantity >= max} onClick={() => onChange(1)}>
        +
      </button>
    </span>
  ) : (
    <button className="add" aria-label={labels.add} onClick={() => onChange(1)}>
      {addLabel}
    </button>
  );
}
