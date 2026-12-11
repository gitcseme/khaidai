import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import { apiUrl, staffPort } from "../local-checkout.mjs";

export default defineConfig({
  plugins: [react()],
  server: {
    port: staffPort,
    strictPort: true,
    proxy: {
      "/api": apiUrl,
      "/hubs": { target: apiUrl, ws: true },
      // Menu photos: the API serves them until a CDN does (their URLs are relative then).
      "/media": apiUrl,
    },
  },
});
