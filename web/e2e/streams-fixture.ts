// The prototype's sample streams (troublecouple-hub-design/app.js), served by the stubbed API so the
// Stream Management page can be compared with the prototype pixel by pixel. November/December = CET (UTC+1).
type Row = [id: string, title: string, game: string, month: number, day: number, hour: number, minute: number, duration: number, status: string, tags?: string[], description?: string];

const ROWS: Row[] = [
  ["s1", "It Takes Two finale: we will (probably) not break up", "It Takes Two", 10, 28, 20, 0, 180, "scheduled", ["Co-op", "Couples", "English", "Chat decides"], "The final chapter. Chat picks a punishment for every fail and we finally settle who the better half is. Giveaway at 500 viewers."],
  ["s2", "Lethal Company with chat: quota or bust", "Lethal Company", 10, 29, 19, 30, 210, "scheduled", ["Viewer games", "Horror", "English"]],
  ["s3", "Valorant ranked grind: road to Diamond", "Valorant", 11, 1, 20, 0, 180, "scheduled", ["Competitive", "FPS", "Dutch"]],
  ["s4", "Phasmophobia nightmare mode with subs", "Phasmophobia", 11, 3, 20, 0, 180, "draft", ["Horror", "Viewer games"]],
  ["s5", "Sinterklaas special: gifts, games & giveaways", "Just Chatting", 11, 5, 19, 0, 240, "scheduled", ["Special", "Giveaway", "Dutch", "Family friendly"]],
  ["s6", "Minecraft Clubhouse: winter village build night", "Minecraft", 11, 6, 19, 30, 180, "scheduled", ["Community", "Chill", "Building"]],
  ["s7", "Helldivers 2: spreading managed democracy (badly)", "Helldivers 2", 11, 8, 20, 0, 180, "scheduled", ["Co-op", "Shooter", "English"]],
  ["s8", "Baldur's Gate 3 couples run: act 2", "Baldur's Gate 3", 11, 10, 20, 0, 240, "draft", ["RPG", "Co-op", "Chat decides"]],
  ["s9", "Community game night: Jackbox", "Jackbox Party Pack", 11, 12, 20, 0, 180, "scheduled", ["Community", "Party", "English"]],
  ["s10", "12-hour winter marathon", "Variety", 11, 19, 10, 0, 720, "scheduled", ["Marathon", "Special", "Variety"]],
  ["p1", "Nightmare difficulty, no flashlights", "Phasmophobia", 10, 26, 20, 0, 195, "ended"],
  ["p2", "Ranked with the Clubhouse", "Valorant", 10, 24, 20, 0, 170, "ended"],
  ["p3", "Quota or divorce", "Lethal Company", 10, 22, 19, 30, 230, "ended"],
  ["p4", "Chapter 5: the snow globe", "It Takes Two", 10, 21, 20, 0, 185, "ended"],
  ["p5", "Clubhouse server: wedding chapel build", "Minecraft", 10, 19, 20, 0, 200, "ended"],
  ["p6", "Duo queue until we fight", "Valorant", 10, 17, 20, 0, 160, "ended"],
  ["p7", "Democracy, now with friends", "Helldivers 2", 10, 15, 19, 30, 210, "ended"],
  ["p8", "Wedding planning Q&A", "Just Chatting", 10, 14, 20, 0, 150, "ended"],
  ["p9", "Ghost hunting with subs", "Phasmophobia", 10, 12, 20, 0, 180, "ended"],
  ["p10", "Valorant ranked", "Valorant", 10, 10, 20, 0, 180, "cancelled"],
  ["p11", "Lethal Company: employee of the month", "Lethal Company", 10, 8, 19, 30, 220, "ended"],
  ["p12", "Chapter 4: the clock tower", "It Takes Two", 10, 7, 20, 0, 175, "ended"],
];

const p2 = (n: number) => String(n).padStart(2, "0");

export const PROTOTYPE_STREAMS = ROWS.map(([id, title, game, month, day, hour, minute, durationMin, status, tags = [], description = ""]) => ({
  id,
  title,
  category: { id: game, twitchId: game, name: game, boxArtUrl: "" },
  startsAt: new Date(Date.UTC(2026, month, day, hour - 1, minute)).toISOString(),
  date: `2026-${p2(month + 1)}-${p2(day)}`,
  time: `${p2(hour)}:${p2(minute)}`,
  durationMin,
  status,
  description,
  tags,
  postDiscordAlert: true,
  cancelReason: null,
  syncStatus: status === "draft" ? "not_synced" : "synced",
  syncError: null,
  stats: null,
  etag: "1",
}));

export const PROTOTYPE_NOW = new Date("2026-11-28T13:50:00Z"); // 14:50 in Amsterdam, the prototype's NOW
