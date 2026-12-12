import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import { apiUrl, staffPort } from "../local-checkout.mjs";

export default defineConfig({
  plugins: [react()],
  // The video trimmer starts its own worker from a file next to it, which pre-bundling would move away.
  // The live client loads lazily, from the api-client; pre-bundled up front, its first load never reloads the page.
  optimizeDeps: { exclude: ["@ffmpeg/ffmpeg"], include: ["@microsoft/signalr"] },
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
