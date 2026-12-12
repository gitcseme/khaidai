/**
 * Every URL of the Staff app, built and matched here only: the Staff screens, a Table's Order, the back office at /admin, a
 * Restaurant's Menu in the back office, and the setup links new Khaidai Admins open.
 */
export type Route =
  | { name: "home" }
  | { name: "kitchen" }
  | { name: "menu" }
  | { name: "team" }
  | { name: "tables" }
  | { name: "tableOrder"; tableId: string }
  | { name: "alerts" }
  | { name: "settings" }
  | { name: "orders" }
  | { name: "backOffice" }
  | { name: "adminMenu"; slug: string }
  | { name: "adminSetup"; setupToken: string };

const SCREEN_PATHS = {
  kitchen: "/kitchen",
  tables: "/tables",
  alerts: "/alerts",
  menu: "/menu",
  team: "/team",
  settings: "/settings",
  orders: "/orders",
} as const;

const TABLE_ORDER = /^\/tables\/([^/]+)$/;
const ADMIN_MENU = /^\/admin\/restaurants\/([^/]+)\/menu$/;
const ADMIN_SETUP = /^\/admin\/setup\/([^/]+)$/;

/**
 * The Route at this path, matched exactly (a trailing slash aside). A path nothing matches is the Staff app's home,
 * or the back office when it's under /admin.
 */
export function routeOf(pathname: string): Route {
  const path = pathname.length > 1 ? pathname.replace(/\/$/, "") : pathname;

  for (const name of ["kitchen", "tables", "alerts", "menu", "team", "settings", "orders"] as const) {
    if (path === SCREEN_PATHS[name]) {
      return { name };
    }
  }

  const tableId = path.match(TABLE_ORDER)?.[1];
  if (tableId) {
    return { name: "tableOrder", tableId: decodeURIComponent(tableId) };
  }

  const slug = path.match(ADMIN_MENU)?.[1];
  if (slug) {
    return { name: "adminMenu", slug: decodeURIComponent(slug) };
  }

  const setupToken = path.match(ADMIN_SETUP)?.[1];
  if (setupToken) {
    return { name: "adminSetup", setupToken: decodeURIComponent(setupToken) };
  }

  return path === "/admin" || path.startsWith("/admin/") ? { name: "backOffice" } : { name: "home" };
}

/** The path that opens this Route. */
export function pathOf(route: Route): string {
  switch (route.name) {
    case "home":
      return "/";
    case "kitchen":
    case "tables":
    case "alerts":
    case "settings":
    case "orders":
    case "menu":
    case "team":
      return SCREEN_PATHS[route.name];
    case "tableOrder":
      return `/tables/${encodeURIComponent(route.tableId)}`;
    case "backOffice":
      return "/admin";
    case "adminMenu":
      return `/admin/restaurants/${encodeURIComponent(route.slug)}/menu`;
    case "adminSetup":
      return `/admin/setup/${encodeURIComponent(route.setupToken)}`;
  }
}
