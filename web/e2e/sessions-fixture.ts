// The prototype's gaming sessions (troublecouple-hub-design/app.js `sessions`, `pastSessions`, S.me), served by the
// stubbed API per tab so the Sessions page can be compared with the prototype at its NOW. The prototype's "Tijme" is
// the channel account here (TroubleCouple).

/** The prototype's at(month, day, hour, minute): Amsterdam wall time in November/December (UTC+1). */
const at = (month: number, day: number, hour = 0, minute = 0) => new Date(Date.UTC(2026, month, day, hour - 1, minute)).toISOString();
const ME = "Tijme";
const NOW = Date.UTC(2026, 10, 28, 13, 50);

type Proto = { id: string; g: string; t: string; d: string; plat: string; max: number; p: string[]; wait?: string[]; host: string; voice: string; who: string; desc: string };

const PLATFORMS: Record<string, string> = { PC: "pc", "Cross-play": "cross_play", Browser: "browser" };
const AUDIENCES: Record<string, string> = { Subscribers: "subscribers", "Discord members": "discord_members", Everyone: "everyone" };
const name = (n: string) => (n === ME ? "TroubleCouple" : n);

const SESSIONS: Proto[] = [
  { id: "g1", g: "Lethal Company", t: "Viewer crew #12: after-stream run", d: at(10, 28, 23, 15), plat: "PC", max: 4, p: ["NachtUil", "LunaByte"], host: "Tijme", voice: "Squad 1", who: "Subscribers", desc: "Quick three-moon run after tonight's stream. Proximity chat, no backseating." },
  { id: "g2", g: "Minecraft", t: "Clubhouse server: winter village", d: at(10, 29, 15), plat: "Cross-play", max: 20, p: ["mossyknight", "kaasbaas", "GG_Wessel", "zoe_plays", "frikandelfanaat", "pixelpanda_", "ravenclaw88", "LunaByte", "Dutchie_Dex", "BramBraadworst", "sunny_sleepz", "NachtUil", "Tijme", "Co-host"], host: "Co-host", voice: "Lobby", who: "Discord members", desc: "Build the winter village around spawn. Bring spruce. Lots of spruce." },
  { id: "g3", g: "Valorant", t: "5v5 customs: Clubhouse vs Mods", d: at(11, 2, 20, 30), plat: "PC", max: 10, p: ["NachtUil", "pixelpanda_", "GG_Wessel", "LunaByte", "Dutchie_Dex", "kaasbaas", "zoe_plays", "mossyknight", "Tijme", "Co-host"], wait: ["ravenclaw88", "frikandelfanaat"], host: "Tijme", voice: "Squad 1", who: "Everyone", desc: "Two teams, best of three on Ascent, Lotus and Sunset. Streamed on Twitch." },
  { id: "g4", g: "Phasmophobia", t: "Ghost hunt with subs", d: at(11, 4, 21), plat: "PC", max: 4, p: ["Co-host", "zoe_plays"], host: "Co-host", voice: "Squad 2", who: "Subscribers", desc: "Professional difficulty, no evidence chat. Cursed possession roulette." },
  { id: "g5", g: "Rocket League", t: "2v2 winter cup", d: at(11, 6, 14), plat: "Cross-play", max: 16, p: ["GG_Wessel", "Dutchie_Dex", "kaasbaas", "ravenclaw88", "pixelpanda_", "mossyknight", "frikandelfanaat", "LunaByte", "BramBraadworst", "NachtUil", "sunny_sleepz"], host: "Tijme", voice: "Stream stage", who: "Everyone", desc: "Single elimination bracket, winners get the Winter Champ role and a sub gift." },
  { id: "g6", g: "Jackbox Party Pack", t: "Quiplash night", d: at(11, 11, 20), plat: "Browser", max: 8, p: ["LunaByte", "zoe_plays", "NachtUil"], host: "Co-host", voice: "Lobby", who: "Discord members", desc: "Party Pack 10. Audience mode for everyone else." },
];

const PAST = [
  { g: "Helldivers 2", t: "Operation: Snowball", d: at(10, 22, 15), n: 4, max: 4, res: "3 of 4 missions cleared", mvp: "kaasbaas" },
  { g: "Minecraft", t: "Build contest: wedding chapel", d: at(10, 15, 15), n: 17, max: 20, res: "Winner: mossyknight", mvp: "mossyknight" },
  { g: "Valorant", t: "Customs: couples vs chat", d: at(10, 11, 20, 30), n: 10, max: 10, res: "Couples won 2-1", mvp: "Dutchie_Dex" },
  { g: "Lethal Company", t: "Viewer crew #11", d: at(10, 8, 23), n: 4, max: 4, res: "Quota met 4 times", mvp: "NachtUil" },
  { g: "Jackbox Party Pack", t: "Halloween Jackbox", d: at(9, 31, 20), n: 8, max: 8, res: "Winner: LunaByte", mvp: "LunaByte" },
];

/** Prototype sStat: Full, else Starting soon within 12 hours, else Open. */
const shown = (s: Proto) => (s.p.length >= s.max ? "full" : new Date(s.d).getTime() - NOW < 12 * 36e5 ? "soon" : "open");

const card = (s: Proto) => ({
  id: s.id,
  title: s.t,
  game: { id: `c-${s.g}`, name: s.g, boxArtUrl: "" },
  startsAt: s.d,
  platform: PLATFORMS[s.plat] ?? "pc",
  maxPlayers: s.max,
  joined: s.p.length,
  waiting: s.wait?.length ?? 0,
  status: "scheduled",
  shownStatus: shown(s),
  host: { id: s.host === ME ? "e2e" : "co-host", name: name(s.host) },
  voice: { id: `v-${s.voice}`, name: s.voice },
  audience: AUDIENCES[s.who] ?? "everyone",
  notes: s.desc,
  players: s.p.map((p) => ({ name: name(p), avatarUrl: null })),
  me: s.p.includes(ME) ? "joined" : null,
  myPosition: null,
  result: null,
  mvp: null,
});

const upcoming = SESSIONS.map(card);

export const SESSIONS_API: Record<string, unknown> = {
  "/api/sessions?tab=upcoming": upcoming,
  "/api/sessions?tab=mine": SESSIONS.filter((s) => s.p.includes(ME) || s.host === ME).map(card),
  "/api/sessions?tab=past": PAST.map((p, i) => ({
    ...card({ id: `p${i + 1}`, g: p.g, t: p.t, d: p.d, plat: "PC", max: p.max, p: [], host: ME, voice: "Lobby", who: "Everyone", desc: "" }),
    joined: p.n,
    status: "completed",
    result: p.res,
    mvp: { name: p.mvp },
  })),
};
