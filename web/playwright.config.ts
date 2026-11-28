import { defineConfig, devices } from "@playwright/test";

// Visual comparison against the prototype (development-roadmap.md, Phase 1 exit). Both sites are served locally:
// the built app with `vite preview` and the prototype with a tiny static server.
export default defineConfig({
  testDir: "e2e",
  timeout: 60_000,
  reporter: process.env.CI ? [["list"], ["html", { open: "never" }]] : "list",
  use: { ...devices["Desktop Chrome"], deviceScaleFactor: 1 },
  webServer: [
    {
      command: "npm run build && npx vite preview --host 127.0.0.1 --port 4173 --strictPort",
      url: "http://127.0.0.1:4173",
      reuseExistingServer: !process.env.CI,
      timeout: 120_000,
    },
    {
      command: "node e2e/serve-prototype.mjs",
      url: "http://127.0.0.1:5500/index.html",
      reuseExistingServer: !process.env.CI,
    },
  ],
});
