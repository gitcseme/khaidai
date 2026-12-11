import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import { apiUrl, staffPort } from "../local-checkout.mjs";

export default defineConfig({
  plugins: [react()],
  // The video trimmer starts its own worker from a file next to it, which pre-bundling would move away.
  optimizeDeps: { exclude: ["@ffmpeg/ffmpeg"] },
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
