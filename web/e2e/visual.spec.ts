import { expect, test } from "@playwright/test";
import { APP, FULL_PAGE, HIDE_SAMPLE_DATA, MAX_DIFF_RATIO, PROTOTYPE, attach, diffRatio, prepare } from "./compare";
import { PROTOTYPE_CLIP_PAGE } from "./clips-fixture";
import { COMMUNITY_API } from "./community-fixture";
import { DISCORD_API } from "./discord-fixture";
import { SESSIONS_API } from "./sessions-fixture";
import { PROTOTYPE_NOW, PROTOTYPE_STREAMS } from "./streams-fixture";

// Phase 1 exit: the design system page and the empty shell match the prototype at 1440, 900 and 390 px.
const WIDTHS = [1440, 900, 390];

for (const width of WIDTHS) {
  test.describe(`${width}px`, () => {
    test.use({ viewport: { width, height: 900 } });

    test(`shell matches the prototype at ${width}px`, async ({ browser }, testInfo) => {
      // The page content is hidden on both sides: Phase 1 compares the frame (sidebar or rail or tab bar, top bar).
      const css = `${HIDE_SAMPLE_DATA} .view { visibility: hidden !important; }`;
      const proto = await browser.newPage({ viewport: { width, height: 900 } });
      const app = await browser.newPage({ viewport: { width, height: 900 } });
      await prepare(proto, `${PROTOTYPE}#overview`, css);
      await prepare(app, `${APP}/`, css);

      const a = await proto.screenshot({ animations: "disabled" });
      const b = await app.screenshot({ animations: "disabled" });
      const { ratio, diff } = diffRatio(a, b);
      await attach(testInfo, `shell-${width}`, a, b, diff);
      expect(ratio, `differing pixels: ${(ratio * 100).toFixed(2)} %`).toBeLessThanOrEqual(MAX_DIFF_RATIO);
    });

    test(`design system page matches the prototype at ${width}px`, async ({ browser }, testInfo) => {
      const css = HIDE_SAMPLE_DATA + FULL_PAGE;
      const proto = await browser.newPage({ viewport: { width, height: 900 } });
      const app = await browser.newPage({ viewport: { width, height: 900 } });
      await prepare(proto, `${PROTOTYPE}#design-system`, css);
      await prepare(app, `${APP}/design-system`, css);

      const a = await proto.screenshot({ fullPage: true, animations: "disabled" });
      const b = await app.screenshot({ fullPage: true, animations: "disabled" });
      const { ratio, diff } = diffRatio(a, b);
      await attach(testInfo, `design-system-${width}`, a, b, diff);
      expect(ratio, `differing pixels: ${(ratio * 100).toFixed(2)} %`).toBeLessThanOrEqual(MAX_DIFF_RATIO);
    });
  });
}

// Phase 4: Stream Management with the prototype's sample streams served by the stubbed API, at the prototype's NOW.
test.describe("Stream Management", () => {
  for (const width of WIDTHS) {
    test(`matches the prototype at ${width}px`, async ({ browser }, testInfo) => {
      // Left out on both sides: game art (drawn from each side's own ids), the account name (real vs sample), gaming
      // sessions (Phase 9) and the sync-status row this phase adds to the detail panel.
      const css = `${HIDE_SAMPLE_DATA} ${FULL_PAGE} .view .th svg, .view .th img { visibility: hidden !important; } .me .who, .cal .ev.sess, [data-added] { display: none !important; }`;
      const options = { viewport: { width, height: 900 }, timezoneId: "Europe/Amsterdam" };
      const proto = await browser.newPage(options);
      const app = await browser.newPage(options);
      await app.clock.setFixedTime(PROTOTYPE_NOW);
      await prepare(proto, `${PROTOTYPE}#streams`, css);
      const upcoming = PROTOTYPE_STREAMS.filter((s) => (s.status === "scheduled" || s.status === "draft") && s.startsAt > PROTOTYPE_NOW.toISOString());
      await prepare(app, `${APP}/streams`, css, {
        "/api/streams": { streams: PROTOTYPE_STREAMS.filter((s) => s.date.startsWith("2026-11") || s.date <= "2026-12-06"), sessions: [] },
        "/api/streams/upcoming": upcoming,
      });

      const a = await proto.screenshot({ fullPage: true, animations: "disabled" });
      const b = await app.screenshot({ fullPage: true, animations: "disabled" });
      const { ratio, diff } = diffRatio(a, b);
      await attach(testInfo, `streams-${width}`, a, b, diff);
      expect(ratio, `differing pixels: ${(ratio * 100).toFixed(2)} %`).toBeLessThanOrEqual(MAX_DIFF_RATIO);
    });
  }
});

// Phase 6: Content & Clips with the prototype's sample clips. Left out on both sides: game art (drawn from each
// side's own ids), the card stats (likes and engagement became views in the first 24 h, D5), the header and result
// counts (the prototype counts its archived clip, which the hub hides), that archived clip itself (D6) and buttons
// the hub adds (data-added: Import all from Twitch, Upload).
test.describe("Content & Clips", () => {
  for (const width of WIDTHS) {
    test(`matches the prototype at ${width}px`, async ({ browser }, testInfo) => {
      const css = `${HIDE_SAMPLE_DATA} ${FULL_PAGE} .view .th svg, .view .th img { visibility: hidden !important; } .me .who { display: none !important; }
        .mstats, .view .ph .tx p, .seg .dim, #cres > .row .mut, .view .row > .mut { visibility: hidden !important; } [data-id="c11"], [data-added] { display: none !important; }`;
      const options = { viewport: { width, height: 900 }, timezoneId: "Europe/Amsterdam" };
      const proto = await browser.newPage(options);
      const app = await browser.newPage(options);
      await app.clock.setFixedTime(PROTOTYPE_NOW);
      await prepare(proto, `${PROTOTYPE}#clips`, css);
      await prepare(app, `${APP}/clips`, css, { "/api/clips": PROTOTYPE_CLIP_PAGE, "/api/clips/to-review": { count: 3 } });

      const a = await proto.screenshot({ fullPage: true, animations: "disabled" });
      const b = await app.screenshot({ fullPage: true, animations: "disabled" });
      const { ratio, diff } = diffRatio(a, b);
      await attach(testInfo, `clips-${width}`, a, b, diff);
      expect(ratio, `differing pixels: ${(ratio * 100).toFixed(2)} %`).toBeLessThanOrEqual(MAX_DIFF_RATIO);
    });
  }
});

// Phase 7: the Discord page with the prototype's sample server. Left out on both sides: game art in the preview
// (drawn from each side's own ids), the review-queue link (its count arrives with the Community phase) and what the
// hub adds (data-added: "Coming later" under birthday shout-outs).
test.describe("Discord", () => {
  for (const width of WIDTHS) {
    test(`matches the prototype at ${width}px`, async ({ browser }, testInfo) => {
      const css = `${HIDE_SAMPLE_DATA} ${FULL_PAGE} .view .th svg, .view .th img { visibility: hidden !important; } .me .who { display: none !important; }
        .view .linkish { visibility: hidden !important; } [data-added] { display: none !important; }`;
      const options = { viewport: { width, height: 900 }, timezoneId: "Europe/Amsterdam" };
      const proto = await browser.newPage(options);
      const app = await browser.newPage(options);
      await app.clock.setFixedTime(PROTOTYPE_NOW);
      await prepare(proto, `${PROTOTYPE}#discord`, css);
      const upcoming = PROTOTYPE_STREAMS.filter((s) => (s.status === "scheduled" || s.status === "draft") && s.startsAt > PROTOTYPE_NOW.toISOString());
      await prepare(app, `${APP}/discord`, css, { ...DISCORD_API, "/api/streams/upcoming": upcoming });
      // The owner chose (30 Nov 2026) to hide quiet channels and put the busiest first, so the Channels card no longer
      // follows the prototype's full server list; it is taken out on both sides.
      for (const page of [proto, app]) {
        await page.evaluate(() => [...document.querySelectorAll(".card")].find((c) => c.querySelector("h3")?.textContent?.startsWith("Channels"))?.remove());
      }

      const a = await proto.screenshot({ fullPage: true, animations: "disabled" });
      const b = await app.screenshot({ fullPage: true, animations: "disabled" });
      const { ratio, diff } = diffRatio(a, b);
      await attach(testInfo, `discord-${width}`, a, b, diff);
      expect(ratio, `differing pixels: ${(ratio * 100).toFixed(2)} %`).toBeLessThanOrEqual(MAX_DIFF_RATIO);
    });
  }
});

// Phase 8: the Community page with the prototype's sample members, queue, activity and events. Left out on both sides:
// game art (drawn from each side's own ids), presence dots on avatars, the Last seen column (the prototype writes
// "Yesterday" and "Banned 12 Nov" by hand), relative times, the KPI deltas (the prototype compares chatters with
// October, the hub counts new chatters) and what the hub adds (data-added).
test.describe("Community", () => {
  for (const width of WIDTHS) {
    test(`matches the prototype at ${width}px`, async ({ browser }, testInfo) => {
      const css = `${HIDE_SAMPLE_DATA} ${FULL_PAGE} .view .th svg, .view .th img { visibility: hidden !important; } .me .who { display: none !important; }
        .view .who .av i, .view .who .av .st, .view .li .tx > span:last-child, .kpi .dl { visibility: hidden !important; } .view table.stack th:last-child, .view table.stack td:last-child, [data-added] { display: none !important; }`;
      const options = { viewport: { width, height: 900 }, timezoneId: "Europe/Amsterdam" };
      const proto = await browser.newPage(options);
      const app = await browser.newPage(options);
      await app.clock.setFixedTime(PROTOTYPE_NOW);
      await prepare(proto, `${PROTOTYPE}#community`, css);
      await prepare(app, `${APP}/community`, css, COMMUNITY_API);

      const a = await proto.screenshot({ fullPage: true, animations: "disabled" });
      const b = await app.screenshot({ fullPage: true, animations: "disabled" });
      const { ratio, diff } = diffRatio(a, b);
      await attach(testInfo, `community-${width}`, a, b, diff);
      expect(ratio, `differing pixels: ${(ratio * 100).toFixed(2)} %`).toBeLessThanOrEqual(MAX_DIFF_RATIO);
    });
  }
});

// Phase 9: the Sessions page (Upcoming, with the counts of all three tabs) with the prototype's sample sessions. Left out on
// both sides: game art (drawn from each side's own ids), the avatars' initials colours, relative times ("Starts in",
// "Today"/"Tomorrow" on the cards) and what the hub adds (data-added).
test.describe("Sessions", () => {
  for (const width of WIDTHS) {
    test(`matches the prototype at ${width}px`, async ({ browser }, testInfo) => {
      const css = `${HIDE_SAMPLE_DATA} ${FULL_PAGE} .view .th svg, .view .th img { visibility: hidden !important; } .me .who { display: none !important; }
        .view .av, .view .hb2 > .dim, .view .hb2 .meta span:last-child, .view .gcard .gb .meta span:first-child, .view .gfoot > .dim { visibility: hidden !important; } [data-added] { display: none !important; }`;
      const options = { viewport: { width, height: 900 }, timezoneId: "Europe/Amsterdam" };
      const proto = await browser.newPage(options);
      const app = await browser.newPage(options);
      await app.clock.setFixedTime(PROTOTYPE_NOW);
      await prepare(proto, `${PROTOTYPE}#sessions`, css);
      await prepare(app, `${APP}/sessions`, css, SESSIONS_API);

      const a = await proto.screenshot({ fullPage: true, animations: "disabled" });
      const b = await app.screenshot({ fullPage: true, animations: "disabled" });
      const { ratio, diff } = diffRatio(a, b);
      await attach(testInfo, `sessions-${width}`, a, b, diff);
      expect(ratio, `differing pixels: ${(ratio * 100).toFixed(2)} %`).toBeLessThanOrEqual(MAX_DIFF_RATIO);
    });
  }
});
