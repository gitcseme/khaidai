import type { Metadata } from "next";
import Form from "next/form";
import Link from "next/link";
import { areaLabel, findRestaurants, getAreas, inLanguage, type Area, type FinderResult } from "@khaidai/api-client";

const api = process.env.KHAIDAI_API_URL ?? "http://localhost:5080";

export const metadata: Metadata = {
  title: "Find a Restaurant · Khaidai",
  description: "Find a Restaurant by its name in Bangla or English, in your Area, and see its Menu before you go.",
};

type FinderPageProps = {
  searchParams: Promise<{ [key: string]: string | string[] | undefined }>;
};

/**
 * The Restaurant finder, the Guest app's home page: Guests find a Restaurant before their visit by its name, in
 * Bangla or English, and by the Area chips. Server-rendered, and a plain GET form with links, so it works on a
 * budget phone before any script has loaded.
 */
export default async function FinderPage({ searchParams }: FinderPageProps) {
  const params = await searchParams;
  const name = first(params.q)?.trim() ?? "";

  const areas = await getAreas({ baseUrl: api });
  if (areas.kind !== "ok") {
    throw new Error(`The Area list failed to load (${areas.kind}).`);
  }

  // Only an Area from the list: a link with anything else shows all of them.
  const area = areas.value.find((a) => a.id === first(params.area)) ?? null;

  const found = await findRestaurants({ name, areaId: area?.id }, { baseUrl: api });
  if (found.kind !== "ok") {
    throw new Error(`The finder failed to load (${found.kind}).`);
  }

  return (
    <main className="finder">
      <header>
        <h1>Find a Restaurant</h1>
        <p lang="bn">রেস্টুরেন্ট খুঁজুন</p>
      </header>

      <Form action="/" className="search" role="search">
        {area && <input type="hidden" name="area" value={area.id} />}
        <input
          type="search"
          name="q"
          defaultValue={name}
          aria-label="Search Restaurants by name"
          placeholder="Name in Bangla or English"
          maxLength={100}
        />
        <button type="submit">Search</button>
      </Form>

      <nav className="chips areas" aria-label="Areas">
        <Link href={finderHref(name, null)} aria-current={area ? undefined : "page"}>
          All areas
        </Link>
        {areas.value.map((a) => (
          <Link key={a.id} href={finderHref(name, a)} aria-current={a.id === area?.id ? "page" : undefined}>
            {chipLabel(a, areas.value)}
          </Link>
        ))}
      </nav>

      {found.value.length === 0 ? (
        <p className="nothing">No Restaurants match.</p>
      ) : (
        <ul className="results">
          {found.value.map((restaurant) => (
            <Result key={restaurant.slug} restaurant={restaurant} />
          ))}
        </ul>
      )}
    </main>
  );
}

/** One Restaurant: its logo, both names, its Area and its top Popular Menu Item, opening its page. */
function Result({ restaurant }: { restaurant: FinderResult }) {
  return (
    <li>
      <Link href={`/r/${restaurant.slug}`} data-testid="finder-result">
        {restaurant.logoUrl ? (
          <img className="logo" src={restaurant.logoUrl} alt="" width={48} height={48} loading="lazy" />
        ) : (
          <span className="logo initials" aria-hidden>
            {restaurant.name.en?.charAt(0)}
          </span>
        )}
        <span className="text">
          <strong>{restaurant.name.en}</strong> <span lang="bn">{restaurant.name.bn}</span>
          {restaurant.area && <small>{areaLabel(restaurant.area, "en")}</small>}
          {restaurant.topPopularMenuItem && (
            <small className="popular">🔥 Popular: {inLanguage(restaurant.topPopularMenuItem, "en")}</small>
          )}
        </span>
        <span className="go" aria-hidden>
          ›
        </span>
      </Link>
    </li>
  );
}

/** The finder with this search and Area; no Area for all of them. */
function finderHref(name: string, area: Area | null) {
  const query = new URLSearchParams();
  if (name) {
    query.set("q", name);
  }
  if (area) {
    query.set("area", area.id);
  }

  return query.size > 0 ? `/?${query}` : "/";
}

/** An Area's name, as its chip shows it; with its city when another city has an Area of the same name. */
function chipLabel(area: Area, all: Area[]) {
  const shared = all.some((other) => other.id !== area.id && other.name.en === area.name.en);

  return shared ? areaLabel(area, "en") : area.name.en;
}

function first(value: string | string[] | undefined) {
  return Array.isArray(value) ? value[0] : value;
}
