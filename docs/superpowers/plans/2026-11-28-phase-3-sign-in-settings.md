# Phase 3 (Sign-in, team and settings basics) Implementation Plan

> Executed inline. One branch (`phase-3/sign-in-settings`) with small commits per step and one pull request for the phase (stacked PRs caused merge trouble in Phase 1).

**Goal:** sign in with the shared `troublecouple` Twitch account (D2c); everyone else is refused; settings basics persisted per user; audit log in place.

**Spec:** `docs/development-roadmap.md` Phase 3, `docs/architecture.md` §6 and §8, `docs/database.md` §3.1–3.2, `docs/api.md` §2–4 and §12, decisions D2c, D3, D18b, D19, D20, D24–D26.

## Steps

| # | Step | Tests |
|---|---|---|
| 1 | Data Protection key ring encrypted with `DataProtection__KeyEncryptionKey` (AES-GCM); `TokenProtector` for platform tokens | Round trip, tampering detected, wrong key fails, missing key fails at startup |
| 2 | Schema: user profile columns, `user_preferences`, `notification_preferences` (8 × 3, prototype defaults), `integrations`, `audit_log`; seeded roles Owner / Co-owner / Moderator | Migration applies; constraints; defaults seeded for a new user |
| 3 | Permissions (D3) as code: permission names, role → permission map, policies; fallback policy requires a signed-in user | Owner has all permissions, moderator areas, anonymous gets 401 |
| 4 | Sign-in: Identity with external logins only, Twitch OAuth (PKCE, broadcaster scopes), only `Bootstrap__OwnerTwitchUserId` may sign in, tokens stored encrypted (D24), audit entries; `GET /api/auth/session` (+ antiforgery token), `POST /api/auth/logout` | Application tests for the sign-in rules with fakes; API tests for session, logout, antiforgery and refusal |
| 5 | `GET/PUT /api/me/profile`, `/api/me/preferences`, `/api/me/notification-preferences`, `GET /api/team`, `GET /api/integrations` | Validation problems with the prototype's messages, persistence |
| 6 | Frontend: session query + auth guard, sign-in page and setup step, account menu with the real user, sign out, antiforgery header | Vitest |
| 7 | Frontend: Settings (Profile, Integrations, Notifications, Appearance persisted per user, Account with Team list) | Vitest |

**Exit:** signing in with the troublecouple account works; any other Twitch account is refused (manual check with the real Twitch app).
