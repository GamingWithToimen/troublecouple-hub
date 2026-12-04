import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";
import { PROTOTYPE_CLIP_PAGE } from "./clips-fixture";
import { COMMUNITY_API } from "./community-fixture";
import { APP, prepare } from "./compare";
import { DISCORD_API } from "./discord-fixture";
import { SESSIONS_API } from "./sessions-fixture";
import { PROTOTYPE_NOW, PROTOTYPE_STREAMS } from "./streams-fixture";

// Phase 11: axe on every page, with the same sample data as the visual comparison. Serious and critical violations
// fail the test; the keyboard walkthrough that axe cannot do is in docs/accessibility.md.
const STREAMS = {
  "/api/streams": { streams: PROTOTYPE_STREAMS, sessions: [] },
  "/api/streams/upcoming": PROTOTYPE_STREAMS.filter((s) => s.status === "scheduled" && s.startsAt > PROTOTYPE_NOW.toISOString()),
};

/** prepare() injects CSS for screenshots; axe sees the page as it is. */
const NO_CSS = "/* no overrides */";

const PAGES: [string, Record<string, unknown>][] = [
  ["/", STREAMS],
  ["/streams", STREAMS],
  ["/clips", { "/api/clips": PROTOTYPE_CLIP_PAGE, "/api/clips/to-review": { count: 3 } }],
  ["/community", COMMUNITY_API],
  ["/discord", { ...DISCORD_API, ...STREAMS }],
  ["/sessions", SESSIONS_API],
  ["/analytics", {}],
  ["/settings/profile", {}],
  ["/settings/integrations", {}],
  ["/settings/notifications", {}],
  ["/settings/appearance", {}],
  ["/settings/account", {}],
  ["/design-system", {}],
];

async function seriousViolations(page: Page) {
  const result = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
  return result.violations
    .filter((v) => v.impact === "serious" || v.impact === "critical")
    .map((v) => `${v.id} (${v.impact}): ${v.help}\n  ${v.nodes.slice(0, 3).map((n) => `${n.target.join(" ")}: ${(n.failureSummary ?? "").split("\n")[1] ?? ""}`).join("\n  ")}`);
}

test.describe("accessibility", () => {
  for (const [path, api] of PAGES) {
    test(`${path} has no serious violations`, async ({ page }) => {
      await page.clock.setFixedTime(PROTOTYPE_NOW);
      await prepare(page, `${APP}${path}`, NO_CSS, api);
      expect(await seriousViolations(page)).toEqual([]);
    });
  }

  test("sign-in has no serious violations", async ({ page }) => {
    await page.route("**/api/**", (route) => route.fulfill({ status: 401, contentType: "application/json", body: "{}" }));
    await page.goto(`${APP}/sign-in`);
    await page.waitForTimeout(300);
    expect(await seriousViolations(page)).toEqual([]);
  });

  test("an open modal has no serious violations", async ({ page }) => {
    await page.clock.setFixedTime(PROTOTYPE_NOW);
    await prepare(page, `${APP}/streams`, NO_CSS, STREAMS);
    await page.keyboard.press("s");
    await expect(page.getByRole("dialog")).toBeVisible();
    expect(await seriousViolations(page)).toEqual([]);
  });
});
