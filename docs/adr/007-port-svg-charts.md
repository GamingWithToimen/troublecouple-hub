# ADR-007: Port the prototype's SVG chart renderer

Status: accepted · 28 Nov 2026

## Context

The prototype draws every chart with one `lineChart()` function (line, area, bar, dashed, step, tooltip, annotation).

## Decision

Port that renderer to a React component instead of adopting a chart library.

## Consequences

Exact visual parity and no chart dependency. We own and test the chart code ourselves (scale and nice-number maths are unit tested).
