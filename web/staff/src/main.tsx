import { StrictMode, useCallback, useEffect, useState } from "react";
import { createRoot } from "react-dom/client";
import { getStaffMe, signOut, type StaffMe } from "@khaidai/api-client";
import { AdminApp } from "./Admin";
import { AdminSetup } from "./AdminSetup";
import { Kitchen } from "./Kitchen";
import { SignIn } from "./SignIn";
import "./styles.css";

const RETRY_MS = 3000;

/** Everything in the Staff app is behind Staff sign-in. One area for now: the Kitchen screen at /kitchen. */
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

  return (
    <>
      <header className="who">
        <span>
          {me.name} · {me.roles.join(", ")}
        </span>
        <button type="button" className="link" onClick={() => void signOut().finally(load)}>
          Sign out
        </button>
      </header>

      {location.pathname.startsWith("/kitchen") ? (
        <Kitchen onSignedOut={load} />
      ) : (
        <p className="empty">Open /kitchen</p>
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
