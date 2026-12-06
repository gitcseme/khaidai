import { StrictMode, useCallback, useEffect, useState } from "react";
import { createRoot } from "react-dom/client";
import { getStaffMe, signOut, staffMenuEditor, type StaffMe, type StaffRole } from "@khaidai/api-client";
import { AdminApp } from "./Admin";
import { AdminSetup } from "./AdminSetup";
import { Kitchen } from "./Kitchen";
import { MenuEditor } from "./MenuEditor";
import { SignIn } from "./SignIn";
import { Team } from "./Team";
import "./styles.css";

const RETRY_MS = 3000;

/** The Staff app's screens, and the Roles that open each (the Role table); the server checks again. */
const SCREENS: { name: string; path: string; roles: StaffRole[] }[] = [
  { name: "Kitchen", path: "/kitchen", roles: ["Kitchen", "Manager", "Owner"] },
  { name: "Menu", path: "/menu", roles: ["Manager", "Owner"] },
  { name: "Team", path: "/team", roles: ["Manager", "Owner"] },
];

/**
 * Everything in the Staff app is behind Staff sign-in: the Kitchen screen and, for Managers and Owners, the Menu
 * editor and the Team.
 */
function StaffApp() {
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

  const path = location.pathname;
  const screens = SCREENS.filter((screen) => me.roles.some((role) => screen.roles.includes(role)));

  return (
    <>
      <header className="who">
        <span>
          {me.name} · {me.roles.join(", ")}
        </span>
        <nav>
          {screens.map((screen) => (
            <a key={screen.path} href={screen.path} aria-current={path.startsWith(screen.path) ? "page" : undefined}>
              {screen.name}
            </a>
          ))}
        </nav>
        <button type="button" className="link" onClick={() => void signOut().finally(load)}>
          Sign out
        </button>
      </header>

      {path.startsWith("/kitchen") ? (
        <Kitchen onSignedOut={load} />
      ) : path.startsWith("/menu") ? (
        <MenuEditor api={staffMenuEditor} onSignedOut={load} />
      ) : path.startsWith("/team") ? (
        <Team me={me} onSignedOut={load} />
      ) : (
        <p className="empty">{screens.length ? "Choose a screen above." : "There's nothing for your Roles here yet."}</p>
      )}
    </>
  );
}

/** The Staff areas, the back office at /admin, and the setup links new Khaidai Admins open. */
function Root() {
  const path = location.pathname;
  const setupToken = path.match(/^\/admin\/setup\/([^/]+)$/)?.[1];

  if (setupToken) {
    return <AdminSetup setupToken={setupToken} onSignedIn={() => location.assign("/admin")} />;
  }

  return path === "/admin" || path.startsWith("/admin/") ? <AdminApp /> : <StaffApp />;
}

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <Root />
  </StrictMode>,
);
