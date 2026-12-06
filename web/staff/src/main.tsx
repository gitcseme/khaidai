import { StrictMode, useCallback, useEffect, useState } from "react";
import { createRoot } from "react-dom/client";
import { getStaffMe, signOut, staffMenuEditor, type StaffMe, type StaffPermission } from "@khaidai/api-client";
import { AdminApp } from "./Admin";
import { AdminSetup } from "./AdminSetup";
import { Kitchen } from "./Kitchen";
import { MenuEditor } from "./MenuEditor";
import { pathOf, routeOf, type Route } from "./routes";
import { SignIn } from "./SignIn";
import { Team } from "./Team";
import "./styles.css";

const RETRY_MS = 3000;

/**
 * The Staff app's screens, each with the permission its API asks for. Which Roles hold it is the server's to say
 * (`me.permissions`), and the server checks again.
 */
const SCREENS: { name: string; route: Route; needs: StaffPermission }[] = [
  { name: "Kitchen", route: { name: "kitchen" }, needs: "Kitchen" },
  { name: "Menu", route: { name: "menu" }, needs: "RunTheRestaurant" },
  { name: "Team", route: { name: "team" }, needs: "ManageStaff" },
];

const NOT_ALLOWED = "Your Roles don't open this.";

/**
 * Everything in the Staff app is behind Staff sign-in: the Kitchen screen and, for Managers and Owners, the Menu
 * editor and the Team.
 */
function StaffApp({ route }: { route: Route }) {
  // undefined: still finding out; null: nobody signed in on this device.
  const [me, setMe] = useState<StaffMe | null | undefined>(undefined);

  const load = useCallback(function loadMe() {
    getStaffMe()
      .then(setMe)
      .catch(() => setTimeout(loadMe, RETRY_MS));
  }, []);

  useEffect(load, [load]);

  if (me === undefined) {
    return <p className="empty">Loading…</p>;
  }

  if (me === null) {
    return <SignIn onSignedIn={load} />;
  }

  const screens = SCREENS.filter((screen) => me.permissions.includes(screen.needs));
  const opened = SCREENS.find((screen) => screen.route.name === route.name);
  const allowed = opened === undefined || screens.includes(opened);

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
        <button type="button" className="link" onClick={() => void signOut().finally(load)}>
          Sign out
        </button>
      </header>

      {!allowed ? (
        <p className="empty">{NOT_ALLOWED}</p>
      ) : route.name === "kitchen" ? (
        <Kitchen onSignedOut={load} />
      ) : route.name === "menu" ? (
        <MenuEditor api={staffMenuEditor} onSignedOut={load} />
      ) : route.name === "team" ? (
        <Team me={me} onSignedOut={load} />
      ) : (
        <p className="empty">{screens.length ? "Choose a screen above." : "There's nothing for your Roles here yet."}</p>
      )}
    </>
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

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <Root />
  </StrictMode>,
);
