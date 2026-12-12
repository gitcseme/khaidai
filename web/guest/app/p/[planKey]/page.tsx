import type { Metadata } from "next";
import { getPlan, getPublicRestaurant, isOpeningSoon } from "@khaidai/api-client";
import { OpeningSoon } from "../../menu/OpeningSoon";
import { WORDS } from "../../menu/words";
import { PlanScreen } from "./PlanScreen";

const api = process.env.KHAIDAI_API_URL ?? "http://localhost:5080";

type PlanPageProps = {
  params: Promise<{ planKey: string }>;
};

// A Plan is only for those given its link: search engines leave it out.
export const metadata: Metadata = { title: "Plan · Khaidai", robots: { index: false, follow: false } };

// Server-rendered like the public page: the Plan and its Restaurant's Menu come in the first response (ADR 0003).
// The server doesn't know the phone, so the page learns who is looking once it loads.
export default async function PlanPage({ params }: PlanPageProps) {
  const { planKey } = await params;

  const plan = await getPlan(planKey, { baseUrl: api });
  if (plan.kind === "notFound") {
    return <PlanGone />;
  }

  // Its Restaurant isn't open to Guests now: it hasn't gone live, or Khaidai Admin has taken it offline.
  if (isOpeningSoon(plan)) {
    return <OpeningSoon />;
  }

  if (plan.kind !== "ok") {
    throw new Error(`The Plan ${planKey} failed to load (${plan.kind}).`);
  }

  const restaurant = await getPublicRestaurant(plan.value.restaurant.slug, { baseUrl: api });
  if (isOpeningSoon(restaurant)) {
    return <OpeningSoon />;
  }

  if (restaurant.kind !== "ok") {
    throw new Error(`The Menu of the Plan ${planKey} failed to load (${restaurant.kind}).`);
  }

  return <PlanScreen initialPlan={plan.value} restaurant={restaurant.value} />;
}

/** A link to a Plan that was deleted, or never was: in both languages, since the Guest hasn't picked one yet. */
function PlanGone() {
  return (
    <main className="gone">
      <h1>{WORDS.en.planGone}</h1>
      <p>{WORDS.en.planGoneAbout}</p>
      <h1 lang="bn">{WORDS.bn.planGone}</h1>
      <p lang="bn">{WORDS.bn.planGoneAbout}</p>
    </main>
  );
}
