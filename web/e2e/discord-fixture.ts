// The prototype's sample Discord server (troublecouple-hub-design/app.js P.discord, `channels`, `roles`, `dmsgs`),
// served by the stubbed API so the Discord page can be compared with the prototype.
import { PROTOTYPE_NOW } from "./streams-fixture";

const ago = (minutes: number) => new Date(PROTOTYPE_NOW.getTime() - minutes * 6e4).toISOString();
const amsterdam = (h: number, m: number) => new Date(Date.UTC(2026, 10, 28, h - 1, m)).toISOString();

export const DISCORD_SESSION = {
  user: { id: "e2e", displayName: "TroubleCouple", twitchLogin: "troublecouple", avatarUrl: null, teamRole: "owner" },
  permissions: [],
  integrations: { twitch: "connected", discord: "connected" },
};

const channel = (id: string, name: string, messagesToday: number, share: number, inVoice = 0, type = "text") => ({ id, name, type, messagesToday, share, inVoice });

export const DISCORD_API: Record<string, unknown> = {
  "/api/auth/session": DISCORD_SESSION,
  "/api/discord/server": {
    name: "TroubleCouple Clubhouse", iconUrl: null, guildId: "4200000000000000001", boostTier: 2, boostCount: 9, createdAt: "2023-03-04T00:00:00Z",
    members: 3184, online: 248, joinedThisWeek: 41, leftThisWeek: 6,
  },
  "/api/discord/notifications": {
    onGoLive: true, onScheduleChange: true, onClipViews: true, onRaid: false, goLiveChannelId: "c-ann", mention: "role:r-pings",
    template: "Hey {role}! {streamer} is live: **{title}** ({game}). Come hang out 💜", welcomeTemplate: "Welcome {member} to the Clubhouse! Say hi in #general 💜", logChannelId: "c-ann",
    channels: [{ id: "c-ann", name: "announcements" }, { id: "c-sched", name: "stream-schedule" }, { id: "c-gen", name: "general" }],
    roles: [{ id: "r-pings", name: "Stream Pings" }],
  },
  "/api/discord/bot": {
    state: "online", username: "TC Bot#4410", version: "2.3.1", upSince: ago(18 * 1440 + 60), latencyMs: 42,
    modules: { goLiveAlerts: true, clipFeed: true, welcomeMessages: true, subscriberRoleSync: true, birthdayShoutouts: false },
  },
  "/api/discord/channels": [
    { category: "Info", voice: false, channels: [channel("w", "welcome", 120, 4), channel("a", "announcements", 86, 12), channel("r", "rules", 0, 1), channel("s", "stream-schedule", 14, 6)] },
    { category: "Community", voice: false, channels: [channel("g", "general", 1932, 100), channel("c", "clips", 241, 38), channel("m", "memes", 612, 64), channel("n", "game-night", 388, 48), channel("p", "pets", 97, 18)] },
    { category: "Voice", voice: true, channels: [channel("v1", "Lobby", 0, 40, 7, "voice"), channel("v2", "Squad 1", 0, 26, 4, "voice"), channel("v3", "Squad 2", 0, 0, 0, "voice"), channel("v4", "Stream stage", 0, 8, 0, "voice")] },
  ],
  "/api/discord/messages/recent": [
    { author: "NachtUil", bot: false, channel: "general", text: "reminder: It Takes Two finale tonight at 20:00, chat punishments list is pinned", at: amsterdam(13, 41) },
    { author: "TC Bot", bot: true, channel: "clips", text: "New clip by pixelpanda_: Duo queue argument, fully subtitled", at: amsterdam(13, 20) },
    { author: "kaasbaas", bot: false, channel: "game-night", text: "who is up for the minecraft build tomorrow? I have 2 stacks of spruce", at: amsterdam(12, 58) },
    { author: "LunaByte", bot: false, channel: "general", text: "9 months!! thank you for the emote unlock 💜", at: amsterdam(12, 41) },
    { author: "mossyknight", bot: false, channel: "memes", text: "posted an image", at: amsterdam(11, 9) },
  ],
  "/api/discord/roles": [
    { id: "1", name: "Streamers", color: "#a78bfa", members: 2, managed: false, syncedWithTwitch: false },
    { id: "2", name: "Moderators", color: "#38bdf8", members: 7, managed: false, syncedWithTwitch: false },
    { id: "3", name: "VIP", color: "#f472b6", members: 18, managed: false, syncedWithTwitch: false },
    { id: "4", name: "Twitch Subscriber", color: "#c084fc", members: 146, managed: true, syncedWithTwitch: true },
    { id: "5", name: "Stream Pings", color: "#fbbf24", members: 1204, managed: false, syncedWithTwitch: false },
    { id: "6", name: "Clubhouse Regular", color: "#4ade80", members: 322, managed: false, syncedWithTwitch: false },
    { id: "7", name: "Winter Champ", color: "#7dd3fc", members: 0, managed: false, syncedWithTwitch: false },
  ],
  "/api/discord/moderation": { automodFilter: true, blockUnknownLinks: true, capsFilter: false, raidProtection: true, slowModeGeneral: false, verificationLevel: "medium" },
};
