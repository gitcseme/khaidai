import { StrictMode, useCallback, useEffect, useState } from "react";
import { createRoot } from "react-dom/client";
import { getStaffMe, signOut, type StaffMe } from "@khaidai/api-client";
import { Kitchen } from "./Kitchen";
import { SignIn } from "./SignIn";
import "./styles.css";

const RETRY_MS = 3000;

/** Everything in the Staff app is behind sign-in. One area for now: the Kitchen screen at /kitchen. */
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

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <StaffApp />
  </StrictMode>,
);
