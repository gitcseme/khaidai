import { poishaFromTaka, takaFromPoisha } from "@khaidai/api-client";

/** Taka as typed ("420" or "420.50") in poisha; NaN when it isn't an amount. */
export const typedPoisha = (taka: string) => (/^\d+(\.\d{1,2})?$/.test(taka.trim()) ? poishaFromTaka(Number(taka)) : NaN);

/** Poisha as an amount to type over: "420", or "420.50" when there are poisha. */
export const typedTaka = (poisha: number) => (poisha % 100 === 0 ? String(takaFromPoisha(poisha)) : takaFromPoisha(poisha).toFixed(2));
