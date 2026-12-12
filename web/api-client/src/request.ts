// The one module that talks HTTP to the Khaidai API: every call answers with an Outcome instead of throwing, so
// callers decide in one place what a signed-out device, a refusal and a lost connection each mean to people.

/** Why a request didn't get what it asked for. */
export type Failure =
  /** Nobody is signed in on this device (any more). */
  | { kind: "signedOut" }
  /** Whoever is signed in may not do this; the API may say why. */
  | { kind: "forbidden"; message: string | null }
  /** There is no such thing (any more); the API may say why. */
  | { kind: "notFound"; message: string | null }
  /**
   * The API refused this request, with a message meant for the person using the app; after a wrong code, how many
   * tries are left; which of Khaidai's fixed limits it hit, if one; and, when it came too soon, how long to wait.
   */
  | {
      kind: "rejected";
      status: number;
      message: string;
      triesLeft: number | null;
      limit: Limit | null;
      retryAfterSeconds: number | null;
    }
  /** The API couldn't be reached, or failed on its side: trying again may work. */
  | { kind: "unreachable" };

export type Outcome<T> = { kind: "ok"; value: T } | Failure;

/** The spam limits a Guest meets: Rounds per phone, lines per Round, quantity per line, phones per Order. */
export const GUEST_LIMITS = ["RoundsPerPhone", "LinesPerRound", "QuantityPerLine", "PhonesPerOrder"] as const;

export type GuestLimit = (typeof GUEST_LIMITS)[number];

/** Khaidai's fixed limits, as a refusal names them: the Guests' spam limits, people per Plan, and Table Messages per Table for Staff. */
export type Limit = GuestLimit | "PeoplePerPlan" | "TableMessagesPerTable";

/** The limit a refusal names, if it is one a Guest meets; Staff's own limits are never theirs. */
export const guestLimit = (limit: Limit | null): GuestLimit | null => GUEST_LIMITS.find((l) => l === limit) ?? null;

export type RequestOptions = {
  /** Where the API is; left out, the app's own origin (which proxies /api to it). */
  baseUrl?: string;
};

/** What one call adds: statuses that, for it, refuse what was sent rather than mean signed out, forbidden or not found. */
export type CallOptions = RequestOptions & { rejects?: readonly (401 | 403 | 404)[] };

const DEVICE_KEY = "kd_device";
const DEVICE_HEADER = "X-Device-Token";

/** Sends one request to the API and tells what came of it. Only a programming error throws. */
export async function request<T>(
  path: string,
  init: RequestInit = {},
  options: CallOptions = {},
): Promise<Outcome<T>> {
  const headers = new Headers(init.headers);

  const mirrored = typeof localStorage === "undefined" ? null : localStorage.getItem(DEVICE_KEY);
  if (mirrored) {
    headers.set(DEVICE_HEADER, mirrored);
  }

  // A file, such as a photo, goes as itself, typed by the browser; everything else is JSON.
  if (init.body && !(init.body instanceof Blob)) {
    headers.set("Content-Type", "application/json");
  }

  let response: Response;
  let text: string;

  try {
    response = await fetch(`${options.baseUrl ?? ""}${path}`, {
      ...init,
      headers,
      credentials: "same-origin",
      cache: "no-store",
    });
    text = await response.text();
  } catch (e) {
    // fetch rejects with a TypeError when the network fails; anything else is a bug to see.
    if (e instanceof TypeError) {
      return { kind: "unreachable" };
    }
    throw e;
  }

  if (response.ok) {
    return { kind: "ok", value: (text ? JSON.parse(text) : undefined) as T };
  }

  return failure(response.status, problem(text), options.rejects ?? []);
}

function failure(status: number, problem: Problem, rejects: readonly number[]): Failure {
  const detail = problem.detail ?? null;

  // A server error, or a proxy that couldn't reach the API. A 503 the API itself answered with words, such as
  // "Opening soon.", is a refusal like any other.
  if (status >= 500 && !(status === 503 && detail !== null)) {
    return { kind: "unreachable" };
  }

  if (!rejects.includes(status)) {
    switch (status) {
      case 401:
        return { kind: "signedOut" };
      case 403:
        return { kind: "forbidden", message: detail };
      case 404:
        return { kind: "notFound", message: detail };
    }
  }

  return {
    kind: "rejected",
    status,
    message: detail ?? `Khaidai couldn't do that (${status}).`,
    triesLeft: problem.triesLeft ?? null,
    limit: problem.limit ?? null,
    retryAfterSeconds: problem.retryAfterSeconds ?? null,
  };
}

/**
 * What a refusal's problem details say: a message meant for the person using the app, the tries left, the limit it
 * hit, and how long to wait.
 */
type Problem = { detail?: string; triesLeft?: number; limit?: Limit; retryAfterSeconds?: number };

/** The problem details in a refusal's body; an empty body says nothing. */
function problem(body: string): Problem {
  try {
    return (JSON.parse(body) as Problem | null) ?? {};
  } catch {
    return {};
  }
}

/**
 * The header that brings back this phone's device token should the browser drop its cookie, for connections the
 * app opens itself, such as the live hub's; none until the token is mirrored.
 */
export function deviceTokenHeaders(): Record<string, string> {
  const mirrored = typeof localStorage === "undefined" ? null : localStorage.getItem(DEVICE_KEY);

  return mirrored ? { [DEVICE_HEADER]: mirrored } : {};
}

/**
 * The device token lives in an httpOnly cookie; we mirror it in local storage so the
 * server can restore it if the browser drops the cookie.
 */
export async function mirrorDeviceToken(): Promise<Outcome<string>> {
  const outcome = await request<{ token: string }>("/api/device");
  if (outcome.kind !== "ok") {
    return outcome;
  }

  localStorage.setItem(DEVICE_KEY, outcome.value.token);

  return { kind: "ok", value: outcome.value.token };
}
