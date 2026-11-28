import { expect, test } from "@playwright/test";
import { APP, FULL_PAGE, HIDE_SAMPLE_DATA, MAX_DIFF_RATIO, PROTOTYPE, attach, diffRatio, prepare } from "./compare";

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
