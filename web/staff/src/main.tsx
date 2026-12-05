import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { Kitchen } from "./Kitchen";
import "./styles.css";

// One route for now: /kitchen/<restaurant-slug>. Staff sign-in arrives in ticket #2.
const slug = location.pathname.match(/^\/kitchen\/([^/]+)/)?.[1];

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    {slug ? (
      <Kitchen restaurantSlug={decodeURIComponent(slug)} />
    ) : (
      <p className="empty">Open /kitchen/&lt;restaurant&gt;</p>
    )}
  </StrictMode>,
);
