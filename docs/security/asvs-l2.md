# OWASP ASVS 4.0.3 level 2: checklist

Status: walked in Phase 11 (4 Dec 2026). One row per requirement group that applies to the hub. "Gap" rows were either
fixed in Phase 11 (with the test that proves it) or are listed in `open-decisions.md`.

The hub is a private web app for a small team: one shared Twitch login (D2c), same-origin SPA + API with cookie auth
(ADR-005), PostgreSQL, a Discord bot, behind Caddy in production.

## V1 Architecture

| Req | Applies | Where met | Notes |
|---|---|---|---|
| 1.1 Secure development lifecycle | yes | `docs/`, ADRs, CI on every PR | Threats per integration in `integrations.md` §5 |
| 1.4 Access control architecture | yes | `AuthSetup` fallback policy (everything needs a session), permission policies per endpoint | Deny by default |
| 1.6 Cryptographic architecture | yes | ADR-010: tokens encrypted with Data Protection, key ring encrypted with `DataProtection__KeyEncryptionKey` | Keys never in the repo |
| 1.14 Configuration | yes | `.env` only, `.env.example` / `.env.production.example` with placeholders; gitleaks in pre-commit and CI | |

## V2 Authentication

| Req | Applies | Where met | Notes |
|---|---|---|---|
| 2.1 Passwords | no | | No passwords: Twitch is the only way in (ADR-004, D2c) |
| 2.2.1 Anti-automation | yes | `SignInRateLimitMiddleware`: 20 sign-in requests per minute per client IP; `SignInRateLimitTests` | **Fixed in Phase 11** |
| 2.2.3 Notify after authentication changes | partly | Sign-ins are written to the audit log | Twitch itself notifies the account |
| 2.5 Credential recovery | no | | Handled by Twitch |
| 2.7/2.8 Out-of-band and MFA | delegated | Twitch 2FA on the troublecouple account is required (D2) | |

## V3 Session management

| Req | Applies | Where met | Notes |
|---|---|---|---|
| 3.2.1 New session token on sign-in | yes | Cookie issued fresh in `AuthController.Complete` | |
| 3.3.1 Logout ends the session | **partly** | `POST /api/auth/logout` deletes the cookie in that browser | Cookie auth has no server-side session list, so a copied cookie stays valid until it expires (14 days, sliding). **Open: D37** |
| 3.3.x Session ends when the account is removed | yes | `OnValidatePrincipal` checks the user still exists on every request; `SignInTests.A_session_of_a_user_that_no_longer_exists_is_refused` | **Fixed in Phase 11** (matters after Delete workspace) |
| 3.4.1–3.4.3 Cookie attributes | yes | Session cookie `HttpOnly`, `SameSite=Lax` (OAuth return), `Secure` outside Development/Testing; external and antiforgery cookies `Secure` in Production | **External and antiforgery cookies fixed in Phase 11** |
| 3.5 Token-based sessions | no | | No bearer tokens in the browser (ADR-005) |

## V4 Access control

| Req | Applies | Where met | Notes |
|---|---|---|---|
| 4.1.1–4.1.3 Enforced server-side, deny by default | yes | Fallback policy + `[Authorize(Policy = Permissions.*)]`; integration tests per role | |
| 4.2.2 CSRF | yes | Antiforgery header on every unsafe request (`ValidateAntiforgeryFilter`), `SameSite` cookies | |
| 4.3.1 Admin interfaces | yes | Integrations, team and Delete workspace need their own permissions | |

## V5 Validation, sanitization and encoding

| Req | Applies | Where met | Notes |
|---|---|---|---|
| 5.1 Input validation | yes | Server-side validation in the application services, ProblemDetails with field errors | Same rules as the zod schemas in the SPA |
| 5.2 Sanitization | yes | Discord templates are validated against a fixed variable list (Phase 7) | No user HTML is rendered |
| 5.3 Output encoding | yes | React escapes by default; no `dangerouslySetInnerHTML` with user data | |
| 5.3.4/5.3.5 SQL injection | yes | EF Core parameters; the only raw SQL is constant | |

## V7 Errors and logging

| Req | Applies | Where met | Notes |
|---|---|---|---|
| 7.1.1/7.1.2 No secrets in logs | yes | Tokens are never logged; JSON logs with correlation id | Checked by searching the log calls in Phase 11 |
| 7.4.1 Generic error message | yes | `GlobalExceptionHandler`: ProblemDetails with a trace id, no stack trace | |

## V8 Data protection

| Req | Applies | Where met | Notes |
|---|---|---|---|
| 8.1 Server-side data protection | yes | Tokens encrypted at rest; backups stay on the server (deploy guide) | |
| 8.2 Client-side | yes | Nothing sensitive in `localStorage`: only UI preferences (appearance, sidebar, a Discord page view choice) | |
| 8.3.x Retention | yes | Daily retention job (Phase 11, `database.md` §6), chat text not stored (D17) | |

## V9 Communication

| Req | Applies | Where met | Notes |
|---|---|---|---|
| 9.1 TLS for all traffic | yes | Caddy with automatic certificates, HSTS in Production | |
| 9.2 Server-to-server TLS | yes | Twitch and Discord over HTTPS/WSS | |

## V10 Malicious code / V11 Business logic

| Req | Applies | Where met | Notes |
|---|---|---|---|
| 10.3 Dependency integrity | yes | `npm ci` with lockfile, NuGet lock via CI restore; `npm audit` and `dotnet list package --vulnerable` in CI | |
| 11.1.2/11.1.4 Rate limits on business flows | yes | Discord posts 10 a minute per user; sign-in 20 a minute per IP | |

## V12 Files and resources

| Req | Applies | Where met | Notes |
|---|---|---|---|
| 12.1.1 Upload size limit | yes | 520 MB request limit on clip uploads (D31) | |
| 12.2.1 File type checked by content | yes | `Mp4Info.Read` parses the file; anything else is refused | |
| 12.3.1 No user-controlled paths | yes | Media files are named by clip id (`FileMediaStore`) | |

## V13 API / V14 Configuration

| Req | Applies | Where met | Notes |
|---|---|---|---|
| 13.1.x API errors and methods | yes | ProblemDetails everywhere, OpenAPI only in Development | |
| 14.4.1–14.4.7 Security headers | yes | `SecurityHeadersMiddleware`: CSP, `nosniff`, `Referrer-Policy`, `Permissions-Policy`, `frame-ancestors 'none'`; HSTS in Production; `SecurityHeadersTests` | **Fixed in Phase 11** |
| 14.5.x Request validation | yes | Forwarded headers trusted only from `Proxy:KnownNetwork`; `SignInRateLimitTests` | **Fixed in Phase 11** |
| 14.2.1 Up-to-date components | yes | Dependency audit in CI on every PR | |
