// The prototype's sample community (troublecouple-hub-design/app.js `members`, `activity`, `events`, `S.mq` and the
// Community KPIs), served by the stubbed API so the Community page can be compared with the prototype.
import { PROTOTYPE_NOW } from "./streams-fixture";

/** The prototype's at(month, day, hour, minute): Amsterdam wall time in November/December (UTC+1). */
const at = (month: number, day: number, hour = 0, minute = 0) => new Date(Date.UTC(2026, month, day, hour - 1, minute)).toISOString();
const ago = (minutes: number) => new Date(PROTOTYPE_NOW.getTime() - minutes * 6e4).toISOString();

type Row = [name: string, role: string, since: string, hours: number, messages: number, lastSeenMinutes: number, online: boolean];

// Last seen is hidden in the comparison (the prototype writes "Yesterday" and "Banned 12 Nov"), so only "Online" matters.
const ROWS: Row[] = [
  ["NachtUil", "mod", "2024-03-15", 412, 18420, 0, true],
  ["pixelpanda_", "mod", "2024-06-15", 356, 14210, 0, true],
  ["GG_Wessel", "vip", "2025-01-15", 248, 9310, 120, false],
  ["LunaByte", "sub", "2025-02-15", 221, 7820, 0, true],
  ["Dutchie_Dex", "sub", "2025-04-15", 187, 6140, 300, false],
  ["mossyknight", "vip", "2024-09-15", 176, 5530, 1440, false],
  ["kaasbaas", "sub", "2025-05-15", 149, 4920, 0, true],
  ["frikandelfanaat", "sub", "2025-07-15", 132, 4410, 4320, false],
  ["ravenclaw88", "follower", "2025-08-15", 98, 2210, 0, true],
  ["zoe_plays", "sub", "2025-10-15", 91, 3120, 60, false],
  ["BramBraadworst", "follower", "2026-11-15", 6, 84, 0, true],
  ["sunny_sleepz", "follower", "2026-11-15", 4, 31, 1440, false],
  ["toxic_tony99", "banned", "2026-10-15", 2, 57, 23040, false],
];

const items = ROWS.map(([name, role, since, watchHours, chatMessages, minutes, online], i) => ({
  id: `m${i + 1}`,
  name,
  role,
  since: `${since}T12:00:00Z`,
  watchHours,
  chatMessages,
  lastSeenAt: ago(minutes),
  online,
  discord: role !== "banned",
}));

export const COMMUNITY_API: Record<string, unknown> = {
  "/api/members": { items, page: 1, totalPages: 1, total: items.length, counts: { all: 13, mod: 2, vip: 2, sub: 5, follower: 3, banned: 1 } },
  "/api/community/summary": {
    followers: { total: 8412, thisMonth: 312 },
    activeChatters: { total: 1206, newThisMonth: 96 },
    subscribers: { total: 146, thisMonth: 9 },
    discord: { connected: true, members: 3184, thisWeek: 41 },
  },
  "/api/moderation/summary": { timeouts: 14, bans: 2, automodHolds: 37 },
  "/api/moderation/queue": [
    { id: "q1", author: "toxic_tony99", text: "[blocked link] free followers here", reason: "Spam link", heldAt: ago(1), memberId: "m13" },
    { id: "q2", author: "anon_4421", text: "you are both trash at this game lol", reason: "Harassment, level 2", heldAt: ago(1), memberId: null },
    { id: "q3", author: "BramBraadworst", text: "GGGGGGGGGGGG LETS GOOOOOOO", reason: "Excessive caps", heldAt: ago(1), memberId: "m11" },
  ],
  "/api/moderation/queue/count": { count: 3 },
  "/api/activity": [
    { id: "a1", type: "follow", actor: "BramBraadworst", text: "BramBraadworst followed", at: at(10, 28, 13, 58) },
    { id: "a2", type: "resubscribe", actor: "LunaByte", text: "LunaByte resubscribed for 9 months", at: at(10, 28, 12, 40) },
    { id: "a3", type: "gift_subs", actor: "GG_Wessel", text: "GG_Wessel gifted 5 subs to the community", at: at(10, 27, 22, 10) },
    { id: "a4", type: "raid", actor: "hollandse_hendrik", text: "hollandse_hendrik raided with 84 viewers", at: at(10, 26, 22, 52) },
    { id: "a5", type: "follow", actor: "sunny_sleepz", text: "sunny_sleepz followed", at: at(10, 26, 21, 30) },
    { id: "a6", type: "discord_join", actor: "frikandelfanaat", text: "frikandelfanaat joined the Discord", at: at(10, 26, 18, 4) },
  ],
  "/api/events": [
    { id: "e1", name: "Minecraft winter village build", type: "gaming_session", startsAt: at(10, 29, 15), discordEventId: null },
    { id: "e2", name: "5v5 customs: Clubhouse vs Mods", type: "gaming_session", startsAt: at(11, 2, 20, 30), discordEventId: null },
    { id: "e3", name: "Sinterklaas special + giveaway", type: "stream_event", startsAt: at(11, 5, 19), discordEventId: null },
    { id: "e4", name: "Discord movie night: Home Alone", type: "discord_event", startsAt: at(11, 9, 21), discordEventId: "1" },
    { id: "e5", name: "12-hour winter marathon", type: "stream_event", startsAt: at(11, 19, 10), discordEventId: null },
  ],
};
