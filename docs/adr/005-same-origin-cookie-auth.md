# ADR-005: Same-origin cookie authentication with antiforgery

Status: accepted · 28 Nov 2026

## Context

The SPA must call the API without exposing tokens to JavaScript.

## Decision

API and SPA share one origin (Vite proxy in development, reverse proxy or static hosting by the API in production). Authentication uses an HttpOnly, Secure, SameSite=Lax cookie. Unsafe requests carry an antiforgery token in `X-XSRF-TOKEN`. SignalR uses the same cookie.

## Consequences

No JWT or tokens in localStorage, no CORS in production. The OAuth redirect requires SameSite=Lax rather than Strict.
