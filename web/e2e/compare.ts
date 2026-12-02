import { writeFileSync } from "node:fs";
import type { Page, TestInfo } from "@playwright/test";
import pixelmatch from "pixelmatch";
import { PNG } from "pngjs";

export const APP = "http://127.0.0.1:4173";
export const PROTOTYPE = "http://127.0.0.1:5500/index.html";

/**
 * The agreed tolerance: at most 2 % of the pixels may differ (web/e2e/README.md).
 * Pixel colour threshold 0.1 absorbs anti-aliasing and font hinting.
 */
export const MAX_DIFF_RATIO = 0.02;

/** CSS applied to both pages: drop the prototype bar, and hide parts that only differ because one side has sample data. */
export const HIDE_SAMPLE_DATA = `
  :root { --accb: var(--acc) !important; } /* D36: darker buttons are intended, not a difference to measure */
  .proto { display: none !important; }
  .stage { display: block !important; background: var(--bg) !important; }
  .ni .ct, .nextcard, .istats, .ib .dot, .me .who b, .me .who small { visibility: hidden !important; }
`;

/** Lets the whole page scroll so a full-page screenshot includes everything inside the app frame. */
export const FULL_PAGE = `
  html, body, #root { height: auto !important; overflow: visible !important; }
  .stage, .app { height: auto !important; overflow: visible !important; }
  .shell { height: auto !important; min-height: 100vh; }
  .main { overflow: visible !important; height: auto !important; }
  .top { position: static !important; }
`;

/**
 * The visual check runs without the API (vite preview): answer it like a signed-in channel account so the shell
 * renders instead of redirecting to sign-in. Everything else under /api is a 404 problem.
 */
async function signedInApi(page: Page, extra: Record<string, unknown>) {
  const json = (body: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(body) });
  await page.route("**/api/**", (route) => {
    const url = new URL(route.request().url());
    const path = url.pathname;
    // A key with a query (e.g. "/api/sessions?tab=past") wins over the bare path.
    if (path + url.search in extra) return route.fulfill(json(extra[path + url.search]));
    if (path in extra) return route.fulfill(json(extra[path]));
    if (path === "/api/auth/session") {
      return route.fulfill(
        json({
          user: { id: "e2e", displayName: "TroubleCouple", twitchLogin: "troublecouple", avatarUrl: null, teamRole: "owner" },
          permissions: [],
          integrations: { twitch: "connected", discord: "disconnected" },
        }),
      );
    }
    if (path === "/api/me/preferences") return route.fulfill(json({ theme: "midnight", accent: "purple", density: "comfortable", sidebarCollapsed: false }));
    return route.fulfill(json({ status: 404, title: "Not found" }, 404));
  });
}

export async function prepare(page: Page, url: string, css: string, api: Record<string, unknown> = {}) {
  if (!url.includes(":5500")) await signedInApi(page, api);
  await page.goto(url);
  await page.addStyleTag({ content: css });
  await page.evaluate(async () => {
    await document.fonts.ready;
  });
  await page.waitForTimeout(300);
}

/** Compares two PNGs; rows that exist in only one image count as fully different. */
export function diffRatio(a: Buffer, b: Buffer): { ratio: number; diff: Buffer } {
  const pa = PNG.sync.read(a);
  const pb = PNG.sync.read(b);
  const width = Math.min(pa.width, pb.width);
  const height = Math.min(pa.height, pb.height);
  const crop = (p: PNG) => {
    const out = new PNG({ width, height });
    PNG.bitblt(p, out, 0, 0, width, height, 0, 0);
    return out;
  };
  const diff = new PNG({ width, height });
  const differing = pixelmatch(crop(pa).data, crop(pb).data, diff.data, width, height, { threshold: 0.1 });
  const total = Math.max(pa.width * pa.height, pb.width * pb.height);
  const missing = total - width * height;
  return { ratio: (differing + missing) / total, diff: PNG.sync.write(diff) };
}

export async function attach(testInfo: TestInfo, name: string, prototype: Buffer, app: Buffer, diff: Buffer) {
  // Also written to test-results/ so a failure can be inspected without the HTML report.
  writeFileSync(testInfo.outputPath(`${name}-prototype.png`), prototype);
  writeFileSync(testInfo.outputPath(`${name}-app.png`), app);
  writeFileSync(testInfo.outputPath(`${name}-diff.png`), diff);
  await testInfo.attach(`${name}-prototype.png`, { body: prototype, contentType: "image/png" });
  await testInfo.attach(`${name}-app.png`, { body: app, contentType: "image/png" });
  await testInfo.attach(`${name}-diff.png`, { body: diff, contentType: "image/png" });
}
