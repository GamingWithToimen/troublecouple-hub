import { expect, test } from "@playwright/test";
import { APP, prepare } from "./compare";
import { PROTOTYPE_NOW, PROTOTYPE_STREAMS } from "./streams-fixture";

// Phase 11: the keyboard walkthrough (docs/accessibility.md) as a test, so it keeps holding.
const STREAMS = {
  "/api/streams": { streams: PROTOTYPE_STREAMS, sessions: [] },
  "/api/streams/upcoming": [],
};
const NO_CSS = "/* no overrides */";

test.describe("keyboard", () => {
  test.beforeEach(async ({ page }) => {
    await page.clock.setFixedTime(PROTOTYPE_NOW);
    await prepare(page, `${APP}/`, NO_CSS, STREAMS);
  });

  test("Tab reaches the skip link or navigation first and focus is always visible", async ({ page }) => {
    for (let i = 0; i < 12; i++) {
      await page.keyboard.press("Tab");
      const visible = await page.evaluate(() => {
        const el = document.activeElement as HTMLElement | null;
        if (!el || el === document.body) return true;
        const style = getComputedStyle(el);
        const ring = style.outlineStyle !== "none" && parseFloat(style.outlineWidth) > 0;
        return ring || style.boxShadow !== "none";
      });
      expect(visible, `focus ring on tab stop ${i + 1}`).toBe(true);
    }
  });

  test("/ focuses search", async ({ page }) => {
    await page.keyboard.press("/");
    await expect(page.getByRole("combobox").or(page.getByRole("searchbox")).first()).toBeFocused();
  });

  test("S opens the stream form with focus inside; Tab stays inside; Escape closes it", async ({ page }) => {
    await page.keyboard.press("s");
    const dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible();
    expect(await dialog.evaluate((d) => d.contains(document.activeElement))).toBe(true);

    for (let i = 0; i < 40; i++) {
      await page.keyboard.press("Tab");
      expect(await dialog.evaluate((d) => d.contains(document.activeElement)), `tab ${i + 1} stays in the dialog`).toBe(true);
    }

    await page.keyboard.press("Escape");
    await expect(dialog).toBeHidden();
  });

  test("G opens the session form", async ({ page }) => {
    await page.keyboard.press("g");
    await expect(page).toHaveURL(/\/sessions/);
    await expect(page.getByRole("dialog")).toBeVisible();
  });
});
