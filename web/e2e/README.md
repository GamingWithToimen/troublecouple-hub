# End-to-end and visual tests (Playwright)

`npx playwright test` (or `make e2e` / `./dev.ps1 e2e`) builds the app, serves it with `vite preview` on port 4173,
serves the prototype (`troublecouple-hub-design/`) on port 5500, and compares them.

## Visual comparison with the prototype

`visual.spec.ts` takes the same screenshot of the prototype and of the app and compares them pixel by pixel
(`pixelmatch`, colour threshold 0.1). There are no stored baselines: the prototype itself is the baseline, so the
test runs the same on Windows, macOS and the Linux CI runner.

| What | Widths | How |
|---|---|---|
| Empty shell (sidebar / rail / drawer + tab bar, top bar) | 1440, 900, 390 | Viewport screenshot of `/` and the prototype's `#overview`; page content hidden on both sides |
| Design system page | 1440, 900, 390 | Full-page screenshot of `/design-system` and the prototype's `#design-system` |

**Agreed tolerance: at most 2 % differing pixels per screenshot** (`MAX_DIFF_RATIO` in `compare.ts`). Rows that exist
in only one screenshot count as fully different, so a change in page height fails quickly.

Hidden on both sides because only the prototype has sample data: nav badge counts, the next-stream card, the
integration pills, the notification dot and the account name.

Known, intentional differences (within the tolerance):

- Clip card: "views in first 24 h" instead of likes and engagement % (decision D5).
- Primary buttons are darker for contrast (decision D36); the comparison uses the prototype's accent instead.
- Responsive section: the Preview buttons open a window of that size instead of switching the prototype's device frame.

On failure, the prototype screenshot, the app screenshot and a diff image are written to `test-results/` and attached
to the HTML report.

Community (Phase 8): `community-fixture.ts` serves the prototype's members, AutoMod queue, activity and events. Hidden on
both sides: presence dots, the Last seen column (the prototype writes "Yesterday" and "Banned 12 Nov" by hand),
relative times, the KPI deltas, and what the hub adds (`data-added`: Link Discord, Create community event).
