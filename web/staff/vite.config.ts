import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

const api = process.env.KHAIDAI_API_URL ?? "http://localhost:5080";

export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      "/api": api,
      "/hubs": { target: api, ws: true },
    },
  },
});
