import { StrictMode, useMemo } from "react";
import { createRoot } from "react-dom/client";
import { getStaffMe, signOut, staffMenuEditor, type StaffPermission } from "@khaidai/api-client";
import { AdminApp } from "./Admin";
import { AdminSetup } from "./AdminSetup";
import { Alerts } from "./Alerts";
import { Kitchen } from "./Kitchen";
import { MenuEditor } from "./MenuEditor";
import { Orders } from "./Orders";
import { Loaded, NOT_ALLOWED, Session, useOutcome } from "./outcomes";
import { pathOf, routeOf, type Route } from "./routes";
import { Settings } from "./Settings";
import { SignIn } from "./SignIn";
import { TableOrderScreen } from "./TableOrder";
import { Tables } from "./Tables";
import { Team } from "./Team";
import "./styles.css";

/**
 * The Staff app's screens, each with the permission its API asks for. Which Roles hold it is the server's to say
 * (`me.permissions`), and the server checks again.
 */
const SCREENS: { name: string; route: Route; needs: StaffPermission }[] = [
  { name: "Kitchen", route: { name: "kitchen" }, needs: "Kitchen" },
  { name: "Tables", route: { name: "tables" }, needs: "TableCodesAndMessages" },
  { name: "Alerts", route: { name: "alerts" }, needs: "RunTheRestaurant" },
  { name: "Orders", route: { name: "orders" }, needs: "OrdersList" },
  { name: "Menu", route: { name: "menu" }, needs: "RunTheRestaurant" },
  { name: "Team", route: { name: "team" }, needs: "ManageStaff" },
  { name: "Settings", route: { name: "settings" }, needs: "RunTheRestaurant" },
];

/**
 * Everything in the Staff app is behind Staff sign-in: the Kitchen screen, the Table Codes and, for Managers and
 * Owners, the Alerts, the Orders list, setting up Tables, the Menu editor, the Team and the Settings.
 */
function StaffApp({ route }: { route: Route }) {
  const { state: me, reload } = useOutcome(getStaffMe);
  const session = useMemo(() => ({ signedOut: () => void reload() }), [reload]);

  if (me.kind === "signedOut") {
    return (
      <Session.Provider value={session}>
        <SignIn onSignedIn={() => void reload()} />
      </Session.Provider>
    );
  }

  return (
    <Session.Provider value={session}>
      <Loaded state={me} loading="Loading…">
        {(me) => {
          const screens = SCREENS.filter((screen) => me.permissions.includes(screen.needs));
          const opened = SCREENS.find((screen) => screen.route.name === route.name);
          // A Table's Order opens from the Tables screen, for those who send Rounds for Guests.
          const allowed =
            route.name === "tableOrder"
              ? me.permissions.includes("SubmitRoundsForGuests")
              : opened === undefined || screens.includes(opened);

          return (
            <>
              <header className="who">
                <span>
                  {me.name} · {me.roles.join(", ")}
                </span>
                <nav>
                  {screens.map((screen) => (
                    <a key={screen.name} href={pathOf(screen.route)} aria-current={screen === opened ? "page" : undefined}>
                      {screen.name}
                    </a>
                  ))}
                </nav>
                <button type="button" className="link" onClick={() => void signOut().then(reload)}>
                  Sign out
                </button>
              </header>

              {!allowed ? (
                <p className="empty">{NOT_ALLOWED}</p>
              ) : route.name === "kitchen" ? (
                <Kitchen />
              ) : route.name === "tables" ? (
                <Tables me={me} />
              ) : route.name === "tableOrder" ? (
                <TableOrderScreen tableId={route.tableId} me={me} />
              ) : route.name === "menu" ? (
                <MenuEditor api={staffMenuEditor} />
              ) : route.name === "alerts" ? (
                <Alerts />
              ) : route.name === "orders" ? (
                <Orders me={me} />
              ) : route.name === "settings" ? (
                <Settings />
              ) : route.name === "team" ? (
                <Team me={me} />
              ) : (
                <p className="empty">
                  {screens.length ? "Choose a screen above." : "There's nothing for your Roles here yet."}
                </p>
              )}
            </>
          );
        }}
      </Loaded>
    </Session.Provider>
  );
}

/** The Staff areas, the back office at /admin, and the setup links new Khaidai Admins open. */
function Root() {
  const route = routeOf(location.pathname);

  switch (route.name) {
    case "adminSetup":
      return (
        <AdminSetup setupToken={route.setupToken} onSignedIn={() => location.assign(pathOf({ name: "backOffice" }))} />
      );
    case "backOffice":
    case "adminMenu":
      return <AdminApp route={route} />;
    default:
      return <StaffApp route={route} />;
  }
}

// Installable as an app (PWA), so the Kitchen tablet opens straight into Kitchen mode.
if ("serviceWorker" in navigator) {
  void navigator.serviceWorker.register("/sw.js").catch(() => {});
}

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <Root />
  </StrictMode>,
);
