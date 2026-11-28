# ADR-004: External-login-only Identity with an allowlist

Status: accepted · 28 Nov 2026

## Context

The hub is private. Storing passwords adds attack surface. Decision D2c: both owners share the `troublecouple` Twitch login.

## Decision

ASP.NET Core Identity with external logins only (no local passwords). Only the configured `Bootstrap__OwnerTwitchUserId` may sign in in v1; that sign-in also grants the broadcaster scopes. The invite and permission model stays in code for future moderators, and the broadcaster token is stored as a workspace integration, separate from user identity.

## Consequences

No password storage or reset flow. The audit log cannot tell the two owners apart. Two-factor authentication on the `troublecouple` Twitch account is essential because that login opens the hub.
