import type { Metadata } from "next";
import { headers } from "next/headers";
import { notFound } from "next/navigation";
import { cache } from "react";
import { areaLabel, getPublicRestaurant, isOpeningSoon, type PublicRestaurant } from "@khaidai/api-client";
import { OpeningSoon } from "../../menu/OpeningSoon";
import { PublicMenu } from "./PublicMenu";

const api = process.env.KHAIDAI_API_URL ?? "http://localhost:5080";

type PublicPageProps = {
  params: Promise<{ slug: string }>;
};

/** The Restaurant's public page, read once per request for both the metadata and the page. */
const load = cache((slug: string) => getPublicRestaurant(slug, { baseUrl: api }));

/**
 * What a link preview shows, on Facebook, Google Maps or in a chat: the Restaurant's names, where it is, and its
 * cover. Its URLs are absolute, on the address the Guest opened, as previews need.
 */
export async function generateMetadata({ params }: PublicPageProps): Promise<Metadata> {
  const { slug } = await params;
  const page = await load(slug);
  if (page.kind !== "ok") {
    return { title: "Khaidai" };
  }

  const restaurant = page.value;
  const title = `${restaurant.name.en} · ${restaurant.name.bn}`;
  const description = describe(restaurant);

  return {
    metadataBase: await origin(),
    title,
    description,
    alternates: { canonical: `/r/${restaurant.slug}` },
    openGraph: {
      type: "website",
      siteName: "Khaidai",
      url: `/r/${restaurant.slug}`,
      title,
      description,
      images: restaurant.previewImageUrl ? [{ url: restaurant.previewImageUrl, width: 1200, height: 630 }] : [],
    },
    twitter: { card: restaurant.previewImageUrl ? "summary_large_image" : "summary" },
  };
}

// Server-rendered, so search engines index the Menu and link previews read the page as real HTML (ADR 0003).
export default async function PublicPage({ params }: PublicPageProps) {
  const { slug } = await params;

  const page = await load(slug);
  if (page.kind === "notFound") {
    notFound();
  }

  // The Restaurant hasn't gone live, or Khaidai Admin has taken it offline.
  if (isOpeningSoon(page)) {
    return <OpeningSoon />;
  }

  if (page.kind !== "ok") {
    throw new Error(`The public page of ${slug} failed to load (${page.kind}).`);
  }

  return <PublicMenu restaurant={page.value} />;
}

/** "Dhaka › Dhanmondi · House 12, Road 5 · the Menu, in Bangla and English." */
function describe(restaurant: PublicRestaurant) {
  const where = [restaurant.area && areaLabel(restaurant.area, "en"), restaurant.address].filter(Boolean).join(" · ");

  return `${where ? `${where}. ` : ""}See the Menu of ${restaurant.name.en} on Khaidai, in Bangla and English.`;
}

/** The address the Guest opened the page on, as the request says, for the preview's absolute URLs. */
async function origin() {
  const request = await headers();
  const host = request.get("x-forwarded-host") ?? request.get("host") ?? "localhost";
  const protocol = request.get("x-forwarded-proto") ?? (host.startsWith("localhost") ? "http" : "https");

  return new URL(`${protocol}://${host}`);
}
