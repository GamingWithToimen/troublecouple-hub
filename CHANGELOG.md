# Changelog

## 1.0.0 – unreleased (set to the merge date)

The first complete version of TroubleCouple Hub, built in phases (docs/development-roadmap.md).

- **Phase 1, Foundations:** the app shell that matches the prototype, design system, Docker development environment, CI.
- **Phase 2, Foundation completion:** the remaining shell, component and tooling work found after Phase 1.
- **Phase 3, Sign-in, team and settings:** Twitch sign-in with the channel account, first-run setup, team roles, profile, notifications and appearance settings.
- **Phase 4, Twitch and Stream Management:** connect Twitch with stored tokens, the stream calendar and list, schedule sync to Twitch through the outbox.
- **Phase 5, Live data and Analytics:** EventSub over WebSocket, the live console over SignalR, per-minute samples and the Analytics page.
- **Phase 6, Content & Clips:** clip and highlight sync, the Clips page with filters and preview, clip uploads.
- **Phase 7, Discord:** connect Discord, TC Bot with go-live alerts, announcements and the Discord page.
- **Phase 8, Community and moderation:** community members from Twitch and Discord, member drawer, AutoMod queue, CSV export.
- **Phase 9, Gaming sessions:** sessions with capacity and waitlist, join with Undo, Discord roles from the hub.
- **Phase 10, Notifications and search:** in-app notifications in real time, Discord DMs with quiet hours, weekly report, global search.
- **Phase 10b, StreamElements:** cancelled; the channel does not use StreamElements.
- **Phase 11, Hardening and release:** CSP and security headers, sign-in rate limit, ASVS L2 checklist, accessibility tests on every page, lazy routes with a bundle budget, retention jobs, Delete workspace, the production image with Caddy, nightly backups with a restore test, and the deploy guide.
