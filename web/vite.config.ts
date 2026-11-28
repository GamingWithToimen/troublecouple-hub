import tailwindcss from "@tailwindcss/vite";
import react from "@vitejs/plugin-react";
import { defineConfig } from "vitest/config";

// API_ORIGIN is the API as seen from the Vite dev server (the `api` service in Docker Compose).
const apiOrigin = process.env.API_ORIGIN ?? "http://localhost:5080";

export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    host: true,
    port: 5173,
    // Same origin for the browser: cookies and SignalR go through the dev server (ADR-005).
    proxy: {
      "/api": { target: apiOrigin, changeOrigin: false },
      "/hubs": { target: apiOrigin, changeOrigin: false, ws: true },
      "/health": { target: apiOrigin, changeOrigin: false },
    },
  },
  test: {
    environment: "jsdom",
    globals: true,
    setupFiles: ["./src/test/setup.ts"],
    include: ["src/**/*.test.{ts,tsx}"],
  },
});
