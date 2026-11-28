# ADR-009: Port the prototype's component CSS and icon sprite

Status: accepted · 28 Nov 2026

## Context

The prototype (`troublecouple-hub-design/`) is the visual source of truth and must not be redesigned. Its look comes from one stylesheet (`app.css`, about 680 lines) with container queries, and from a hand-made Lucide-style SVG sprite with 57 icons. Rewriting every rule as Tailwind utilities, or swapping the sprite for `lucide-react`, would introduce small visual differences on every screen.

## Decision

- Tokens live in `web/src/styles/tokens.css` and are mapped to Tailwind v4 with `@theme inline` (ADR-006).
- The prototype's component rules are ported as-is into `web/src/styles/components.css` inside `@layer components`, with the same class names. React components render those classes. Tailwind utilities are used for page-level layout and one-offs.
- Tailwind's Preflight reset is **not** loaded: the prototype ships its own base styles and Preflight would change them (for example `svg { display: block }`).
- Icons come from the prototype's sprite, embedded in `web/index.html`, through an `<Icon name>` component with a typed name list.
- Prototype-only parts are left out: the device bar, the device stage and "Preview live state".

## Consequences

Reviewers can compare a screen with the prototype class by class, and visual regression tests can use the prototype as the baseline. The styles are less "Tailwind-native"; new screens should still reuse the ported component classes before adding utilities. `lucide-react` is not a dependency.
