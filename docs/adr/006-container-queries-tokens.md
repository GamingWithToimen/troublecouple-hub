# ADR-006: Container queries and CSS-variable tokens with Tailwind v4

Status: accepted · 28 Nov 2026

## Context

The prototype is responsive through container queries on the app frame and switches accent, OLED and density at runtime through CSS variables (decision D14: Tailwind v4).

## Decision

Design tokens live as CSS variables in `tokens.css` and are mapped with Tailwind v4 `@theme`. Layout breakpoints (1180, 1100, 860, 680 px) are container queries on the app frame, not viewport media queries.

## Consequences

Visual parity with the prototype, runtime theme switching without rebuilds, and no container-queries plugin. Tailwind v3 config excerpts from the handoff do not apply.
