# TroubleCouple Hub: design analysis

Status: draft for review · Phase 1 · 28 Nov 2026

Sources inspected (all of them, in full):

- `troublecouple-hub-design/index.html`: shell markup, SVG icon sprite (61 icons, Lucide-style), logo.
- `troublecouple-hub-design/app.css`: design tokens, every component style, responsive container queries.
- `troublecouple-hub-design/app.js`: sample data, every page renderer, forms, validation, overlays, router, keyboard handling.
- *TroubleCouple Hub: Developer handoff* (Claude Doc): routes, tokens, component inventory, states, form rules, chart contracts, action table, proposed folder structure.

No other assets exist: no image files, no fonts (Google Fonts Inter + Sora), no real data. Thumbnails are generated SVG "game art". The prototype is the visual source of truth; this document only describes it and flags places where the real platforms cannot deliver what the prototype shows.

---

## 1. Pages and screens

| Route (React) | Prototype hash | Page | Main sections |
|---|---|---|---|
| `/sign-in` | `#sign-in` | Sign in + first-run setup | Brand panel with three bullets; "Continue with Twitch"; "Continue with Discord" (moderators invited via Discord); after sign-in: setup checklist (Twitch done, connect Discord, invite co-host by Twitch username), "Go to dashboard" |
| `/` | `#overview` | Overview | Greeting + one primary action; Twitch-disconnected banner; stream status console (offline countdown or live: viewers, chat/min, new follows); Last 7 days KPIs (4) + Quick actions with to-do counts; viewer chart (last 10 streams); Discord activity (online now, messages today, 14-day bars, top 3 channels); recent clips (4); upcoming community events |
| `/streams` | `#streams` | Stream Management | Calendar / List toggle; month calendar (Mon start, streams + sessions); stream detail panel; upcoming streams table; past streams table (List view only) |
| `/clips` | `#clips` | Content & Clips | "Sync from Twitch", "New highlight"; filter bar (search, type, game, status, sort, grid/list); result count + clear filters; media grid/list; clip preview modal |
| `/community` | `#community` | Community | 4 KPI tiles (followers, active chatters 30d, subscribers, Discord members); members table + role filter + search; moderation stats + held-for-review queue; recent activity feed; community events (4 tiles); "Export list" (CSV), "Create event" |
| `/discord` | `#discord` | Discord | Not-connected empty state, or: server header (members, online, joined/left this week); stream notification settings + live Discord message preview; TC Bot card (status, version, uptime, latency, module switches, restart, logs); channels with message counts / voice occupancy; recent messages; roles; moderation tools |
| `/sessions` | `#sessions` | Gaming Sessions | Tabs Upcoming / Joined by me / Past; next-session hero; game cards with slots bar and join button; past sessions table (result, MVP) |
| `/analytics` | `#analytics` | Analytics | Range switch (7d, 30d, 90d, 12m) + Copy CSV; 5 KPI tiles with sparklines; viewers over time; retention; followers gained; categories bar list; community growth; best 5 streams; audience heatmap |
| `/settings/:tab` | `#preferences` | Settings | Sub-nav: Profile, Integrations, Notifications, Appearance, Account (incl. Team and Danger zone) |
| `/design-system` | `#design-system` | Design system | Living style guide. Keep as a dev-only route for visual QA |

Overlays (not routes): schedule/edit stream modal, gaming session form (wide), session detail modal, clip preview modal, member drawer, create community event, Discord announcement, connect flow (2–4 steps, waiting, success, failure), disconnect confirm, delete-workspace confirm. Menus: Create (quick actions), notifications, account, global search results.

## 2. Navigation and routing

- Sidebar groups: (top) Overview · **Broadcast**: Stream Management, Content & Clips · **Community**: Community, Discord, Gaming Sessions · **Insights**: Analytics, Settings.
- Sidebar badges mean only "needs your attention": drafts to publish (Streams), clips processing/draft (Clips), held chat messages (Community), integrations in error or not connected (Settings, amber). Overview shows `LIVE` while live.
- Sidebar footer: integration status pills (Twitch, Discord) linking to Settings → Integrations; Next stream card (or live card); Collapse button (persisted).
- Top bar: menu button (phone), H1 page title, global search (`/`), Create menu, notifications bell with unread dot, account menu (switch account, Settings, Design system, Keyboard shortcuts, Sign out).
- Mobile tab bar: Home, Streams, Create (+ FAB opens the quick-actions menu), Sessions, More (opens the sidebar drawer).
- Deep links the prototype uses: Settings tab jumps (`setjump`), calendar month, clip filters (handoff asks to keep clip filters in the URL query).
- Keyboard: `/` search, Enter opens the first result, `S` new stream, `G` new session (ignored while typing or with an overlay open), Escape closes overlays, Enter/Space activate focusable rows and calendar days.
- Auth: `/sign-in` is the only public route. All others sit behind an auth guard inside `AppShell`.

## 3. Reusable UI components

The design system page and the handoff list the same inventory. Grouped:

- **Primitives:** Button (primary, secondary, ghost, danger, confirm, twitch, discord × sm/md/lg, icon-only, loading, disabled), Icon, Badge (status tones with dot, role tones without), Tag (removable), Avatar (hashed hue, presence dot) and AvatarStack, Card/CardHeader, TextField, TextArea, Select, input-with-icon, Switch, Checkbox, RadioCard, Stepper, SegmentedControl, Tabs (with counts), Menu, Tooltip (`data-tip`), Modal (narrow/default/wide, bottom sheet on phone), Drawer (right, 420 px), Toast (success/error/info, Undo), EmptyState, Skeleton, Spinner, Alert/ErrorBox (error/warning/info).
- **Layout:** AppShell, Sidebar, NavItem, IntegrationStatusPills, NextStreamCard, TopBar, GlobalSearch, QuickActionsMenu, NotificationsMenu, AccountMenu, MobileTabBar, PageHeader, IntegrationBanner.
- **Data display:** KpiTile (value, ▲/▼ delta, previous value, sparkline), Sparkline, LineChart (line, area, bar, dashed, step; tooltip; one annotation; end labels), BarList, Heatmap, DataTable (clickable rows, "stack" layout and `hide-m` columns on phones).
- **Media:** GameArt (generated SVG from game name + seed), MediaCard (grid/list).
- **Domain:** listed per feature in `architecture.md` §4.

Nothing in the prototype is one-off except the chart drawings, which are themselves one reusable `lineChart()` function.

## 4. Colour palette and typography

Dark only (`color-scheme: dark`). Tokens are CSS variables and must stay that way so accent and OLED can switch at runtime.

| Token | Value | Use |
|---|---|---|
| `--bg` | `#08080c` | App background |
| `--s1` … `--s4` | `#0f0f15`, `#15151d`, `#1c1c26`, `#262633` | Cards/sidebar, hover/inset, chips/tracks, selected |
| `--line` / `--line2` | `#22222d` / `#30303e` | Card borders / control borders |
| `--ink` / `--ink2` / `--ink3` | `#eeeef4` / `#acacbf` / `#8484a0` | Text: primary 16.9:1, secondary 8.6:1, meta 5.3:1 |
| `--acc` / `--acc2` | `#8b5cf6` / `#a78bfa` | Primary action, focus / accent text and icons |
| `--blue`, `--cyan` | `#3b82f6`, `#38bdf8` | Support, second chart series |
| `--live` | `#f43f5e` | Live only |
| `--ok`, `--warn`, `--err` | `#22c55e`, `#f5a524`, `#f04848` | State only |
| Discord / Twitch | `#5865f2` / `#9146ff` | Brand surfaces and connect buttons |

- Accent themes (`html[data-accent]`): purple (default), blue `#3b82f6/#7cb0ff`, cyan `#0ea5e9/#5cc8f7`, magenta `#c026d3/#e47cf0`.
- OLED theme (`html[data-bg=oled]`): bg `#000`, s1 `#07070a`, s2 `#0e0e13`, s3 `#16161d`, line `#1b1b23`. Light theme is shown disabled ("coming soon").
- Density (`html[data-density=compact]`): card padding 14 px.
- Radii 6/10/14/20 (+8 small buttons, 99 pills). Shadows `--sh1` (card inset), `--sh2` (menus), `--sh3` (modals), `--glow` (primary buttons only).
- Typography: **Sora** 500–700 for titles and numbers (scoreboard feel, tabular numerals for KPIs); **Inter** 400–700 for interface text. Body 14/1.5; minimum 12 px; inputs 16 px on phones.
- Motion 120–220 ms ease-out; live dot pulse 1.6 s; everything off under `prefers-reduced-motion`.

## 5. Layout and responsive behaviour

- Shell: 248 px sidebar (76 px rail when collapsed) + sticky 68 px top bar (blurred) + content max 1420 px, padding 28, gaps 20.
- **Responsiveness uses container queries on the app frame** (`container: app`), not viewport media queries. Breakpoints: 1180, 1100, 860, 680 px (plus 700 for the prototype bar only, which is not part of the product).
  - > 1180: full sidebar, two-column grids (`c84` = 2:1 etc.), 4-column KPI rows.
  - 1101–1180: KPI rows to 2 columns, overview console stacks.
  - 861–1100: forced icon rail with hover labels, grids stack, settings sub-nav scrolls horizontally.
  - 681–860: search collapses to an icon, 3-column grids become 2, Create shows icon only.
  - ≤ 680: drawer sidebar + bottom tab bar, padding 16 (bottom 96), modals become bottom sheets, tables stack, calendar events become 6 px bars, toasts above the tab bar.
- Charts redraw on resize (ResizeObserver) and drop labels/annotations under 520 px.

## 6. Existing interactions

- Menus close on outside click, Escape, or choosing an item. Modals trap focus, focus the first field, close on Escape/X/backdrop, return focus.
- Toasts auto-dismiss after 4.2 s, 7 s with Undo. Undo exists for: join/leave session, delete stream, disconnect integration, archive clip (demo).
- Destructive confirmation: Delete stream is a second click; Delete workspace requires typing `TroubleCouple`; Ban "needs confirmation" with a reason.
- Optimistic/instant updates: mod queue allow/deny, clip status change, nav badge counts, Discord message preview on every keystroke, template variable insertion at the caret.
- Calendar: click a stream chip to select; click an empty future day to create (prefilled 20:00); past day → info toast; on phones tapping a day with a stream selects it.
- Duplicate/Reschedule: form prefilled, +7 days (at least 2 days ahead).
- Stream lifecycle: draft → scheduled (Publish) → live → ended; draft/scheduled → cancelled. Drafts never reach Twitch or Discord.
- Session lifecycle: open / soon (< 12 h) / full (waitlist) / past. Join button has four states.
- Connect flows: permissions list → (Discord: choose server) → waiting for provider window → success or failure modal with Try again.
- "Preview live state" button on the Overview is a prototype-only toggle; in the product live state comes from Twitch.
- "Switch account" (Owner ↔ Co-host) without reload. See decision D2.
- Prototype-only controls to drop: the top prototype bar (device switch), "Preview live state", sample-data toasts like "In the real app this opens…".

## 7. Forms, inputs and validation

Validate on submit, then live per field after the first error; errors replace the hint, carry an icon and text (never colour only). Server is authoritative and returns RFC 7807 `ValidationProblemDetails`; the client maps field errors to fields.

| Form | Fields and rules |
|---|---|
| Schedule/edit stream | Title required, 1–140, live counter · Category required (Twitch category) · Status Scheduled/Draft · Date (min today) + start time, combined Europe/Amsterdam time in the future, stored UTC · Length 60–720 from a fixed list · Description ≤ 300 · Tags 0–10, each 1–25, unique case-insensitive, Enter adds, Backspace removes · "Post a go-live alert" switch (ignored for drafts) · Edit adds two-step Delete |
| Gaming session | Game (picker, first preselected) · Title 1–80 · Date + time in the future · Max players 2–32 (default 4) · Platform (6 values) · Voice channel (Discord voice channels) · Who can join (4 values) · Notes ≤ 500 · "Add me as a player" (default on) |
| Community event | Name 1–80 · Type (Discord event / Stream event / Gaming session) · Date + time in the future |
| Discord announcement | Channel · Mention (@Stream Pings / none / @everyone, confirm @everyone) · Message 1–2,000 |
| Stream notification settings | 4 switches · channel · mention · template 1–2,000 with only `{streamer} {title} {game} {role} {link}`; unknown variables are an error; `**bold**` renders |
| Profile | Display name 1–25 · Twitch handle read-only · Bio ≤ 300 · Language (English/Nederlands) · Time zone (IANA) · Pronouns ≤ 20 · Avatar image, square, ≥ 256 px, ≤ 5 MB |
| Notification preferences | 8 events × In-app / Email / Discord DM · Quiet hours 01:00–09:00 |
| Appearance | Theme (Midnight, OLED; Light disabled) · Accent (4) · Density (2) · Collapse sidebar; instant, persisted per user |
| Account | Email valid · Change password (reset link) · 2FA status · Team invite: Twitch username 4–25 `[A-Za-z0-9_]` |
| Delete workspace | Confirm disabled until input equals `TroubleCouple` |
| Member note | ≤ 500, team-only |
| Clip status | Published / Processing (read-only, set by sync) / Draft / Archived |

All forms: Cancel asks "Discard changes?" only when dirty; submit shows loading; double submit blocked.

## 8. Charts and required data

12 data visuals. The API should return chart-ready series (see `api.md` §Analytics).

| Visual | Data per point | Can Twitch/Discord provide it? |
|---|---|---|
| Overview viewer chart (last 10 streams) | date, title, avg, peak | Yes, from our own per-minute polling of Helix `Get Streams` while live |
| Last 7 days KPIs | avg viewers, followers gained, peak, hours streamed; previous period | Yes (polling + EventSub follows) |
| Discord messages, 14 days | date, count; online now; messages today | Yes, counted by the bot from `MESSAGE_CREATE`; online from guild `approximate_presence_count` |
| Analytics KPI tiles (5) | avg, peak, followers, hours, **avg watch time** | **Avg watch time: no.** Twitch exposes it only in the Creator Dashboard, not in the API |
| Viewers over time | per stream (7/30/90d) or per month (12m) | Yes |
| **Viewer retention** | % still watching per 15 min, last stream vs 30-day avg | **No.** Twitch has no per-viewer retention API. We can only show concurrent viewers as % of the starting audience, which is a different metric |
| Followers gained | per stream / per month | Yes (follow events timestamped and attributed to the stream that was live) |
| Categories | game, hours, avg viewers | Yes |
| Community growth (12 months) | followers total, Discord members per month | Yes, but **only from the day the hub starts taking snapshots**. No history before that |
| Best streams | title, game, date, avg, peak, length, followers | Yes |
| **Audience heatmap** | share of weekly peak audience online per day × hour | **No.** Twitch does not say when followers are online. We can only show average viewers by start hour for streams you actually ran |
| Channel activity | channel, messages today, share | Yes (bot) |

Common rules: title states the finding with its number, nice-number y-axis (6 ticks), dashed grid, tooltip with vertical guide, one "best" annotation, `role="img"` + `aria-label` summary, deltas `(cur−prev)/prev` rounded, no delta when previous is missing.

Important consequence: **analytics starts empty** on day one. Twitch offers no historical viewer API, so every chart fills as streams happen after go-live (decision D9).

## 9. Loading, error and empty states

- **Loading:** skeleton blocks shaped like the content (shimmer 1.2–1.4 s); analytics hides values and shimmers charts and KPIs while a range loads; buttons show a centred spinner and keep width; connect flow has a waiting spinner.
- **Empty:** icon tile + title saying why + one next action. Present for: no clips match filters, no sessions joined, mod queue clear, no members found, no streams in range, Discord not connected (Overview card and full Discord page), search with no results.
- **Error:** red Alert with cause and retry, last data stays visible ("Could not load analytics · Twitch returned 503"); amber warning for integration problems ("Token expired on 27 Nov"); info tone for hints ("Draft streams are hidden"); failed connection modal ("This Google account has no YouTube channel"); error toast ("Could not save stream · Twitch did not respond. Your changes are kept"); clipboard blocked toast.
- **Integration-dependent:** Twitch disconnected → amber banner on Overview, Streams, Clips, Analytics showing data "from the last sync"; sidebar pill; Settings badge.

Missing in the prototype (to add during build, using the existing components, no new visuals): a page-level loading skeleton for each page's first load, a generic "something went wrong" route error, a 404 page, a "no access" state for moderators (decision D3), an empty Overview before the first stream.

## 10. Required external integrations

| Integration | Shown as | Needed for |
|---|---|---|
| **Twitch** (Helix API, EventSub, OAuth) | Connected | Sign-in, schedule, categories, live status, viewer counts, followers, subs, raids, clips, highlights (videos), chat counts, AutoMod queue, timeouts/bans/VIP |
| **Discord** (OAuth, bot gateway, REST) | Connected | Optional sign-in for invited mods, server stats, channels, roles, go-live alerts, announcements, clip feed, welcome messages, role sync, scheduled events, AutoMod/safety settings, session posts, DMs |
| YouTube | Not connected | Upload approved highlights |
| StreamElements | Needs attention | Alerts, tips, loyalty points next to Twitch data. **Dropped 4 Dec 2026 (D4b)** |
| Kick | Unavailable ("planned for 2027") | Nothing in v1 |
| Email (not shown as an integration) | Notification matrix "Email" column, password reset, weekly report | An SMTP/transactional mail provider |

Detail per integration, scopes and known API limits: `integrations.md`.

---

## Places where the prototype promises something the platforms cannot deliver

These need a decision before we build them (all listed in `open-decisions.md`):

1. Clip **likes** and **engagement %**: Twitch clips have views but no likes.
2. **Retention**, **avg watch time** and **audience heatmap**: not in the Twitch API.
3. **New highlight** (VOD picker export): Twitch has no API to create highlights.
4. **Watch hours** per member: not in the API; only approximable from chatter lists while live.
5. **Held for review** on Discord: Discord AutoMod blocks messages but cannot release them, so "Allow" only works for Twitch.
6. **Tags** with spaces ("Viewer games"): Twitch channel tags allow no spaces. Twitch schedule segments have no description or tags at all.
7. **One member list across Twitch and Discord**, and actions "applied on Twitch and Discord": requires knowing which Discord user is which Twitch user.
8. Bio "shown on your public community page": no public page exists in the design.
9. Past session **Result** and **MVP**: there is no form to enter them.
