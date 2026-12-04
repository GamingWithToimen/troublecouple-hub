# Accessibility

Target: WCAG 2.1 AA. Checked in Phase 11 (4 Dec 2026). Both checks run in CI with every Playwright run.

## Automated: axe on every page (`web/e2e/a11y.spec.ts`)

Every route (Overview, Stream Management, Content & Clips, Community, Discord, Sessions, Analytics, all Settings
tabs, Design system, Sign-in) and an open modal, with the visual comparison's sample data. Serious and critical
violations fail the test.

Fixed in Phase 11:

| Rule | Where | Fix |
|---|---|---|
| nested-interactive | Stream calendar: the day was a button around its stream buttons | The day is a separate button behind its streams (`.dc-plan`) |
| label-content-name-mismatch | Sidebar integration pills, account menu, tabs with counts, session cards | Named by their visible text, with screen-reader-only text instead of an `aria-label` that hid it |
| color-contrast | Counts on the selected segment (Content & Clips), amber badges in list rows (Community) | `--ink2` on the selected segment; list rows no longer override the badge colour |

## Keyboard (`web/e2e/keyboard.spec.ts`)

| Check | Result |
|---|---|
| Every tab stop on the Overview shows a focus ring | Pass |
| `/` focuses search | Pass |
| `S` opens the stream form, focus lands inside, Tab stays inside (40 presses), Escape closes it | Pass |
| `G` opens the session form | Pass |
| Focus returns to the opener when a modal closes | Built into `Modal` (unit-tested) |

Not automated, checked by hand when a screen changes: reading order with a screen reader (NVDA on Windows) and
the phone layout with VoiceOver.
