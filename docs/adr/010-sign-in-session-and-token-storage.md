# ADR-010: Sign-in, session and token storage (Phase 3)

Status: accepted, 28 Nov 2026

## Context

D2c: one shared troublecouple account signs in with Twitch; only the channel owner may enter. D24: the broadcaster token is stored now, so later phases can use it. ADR-005: same-origin cookies, no tokens in the browser.

## Decision

- **ASP.NET Core Identity, external logins only** (`AddIdentityCore`, no passwords). Twitch is the only login provider (`AspNet.Security.OAuth.Twitch`, PKCE, `SaveTokens`). A short-lived `tc_external` cookie holds the OAuth result until `/api/auth/complete` decides.
- **Allow-list of one:** `/api/auth/complete` lets in only `Bootstrap__OwnerTwitchUserId`. Any other account gets `/sign-in?error=not_allowed`, no user row, and an `auth.sign_in_refused` audit entry.
- **Session:** the `tc_session` cookie (HttpOnly, SameSite=Lax for the OAuth return, Secure outside development, 14 days sliding). The API answers 401/403 problems; it never redirects. Every endpoint needs a session unless it is marked anonymous (fallback policy). Permissions are claims derived from the team role in code (D25).
- **Antiforgery:** `/api/auth/session` sets a readable `XSRF-TOKEN` cookie. The SPA sends it as `X-XSRF-TOKEN` on every unsafe request. `ValidateAntiforgeryFilter` checks it (MVC's `AutoValidateAntiforgeryToken` needs the Razor view services, which an API does not register).
- **Tokens at rest:** access and refresh tokens are encrypted with Data Protection (`ITokenProtector`, purpose `TroubleCouple.Integrations.Tokens.v1`). The key ring sits in PostgreSQL and is itself encrypted with AES-GCM using `DataProtection__KeyEncryptionKey` from `.env`. A database dump alone does not reveal tokens.
- **Twitch is optional at startup:** without `Twitch__ClientId`, the handler is not registered. The API runs and `/api/auth/login/twitch` answers 503 with what to set.
- **Appearance per user:** the SPA loads `/api/me/preferences` after sign-in and saves every change. `localStorage` remains a fast first paint.

## Consequences

- Twitch password and 2FA protect the hub; Settings → Account has no email or password (D18b, D2c).
- Rotating `DataProtection__KeyEncryptionKey` makes stored keys unreadable. Users then sign in again and tokens are re-issued.
- Moderator invitations (later) only need extra users and per-area grants; the policies already exist.
