// The prototype's sample clips (troublecouple-hub-design/app.js `clips`), served by the stubbed API so the Content &
// Clips page can be compared with the prototype. November = CET (UTC+1). D5: no likes, so views stand in for the
// first-24-hour count. The archived clip (c11) is left out: the hub hides archived items unless asked (D6).
type Row = [id: string, title: string, game: string, kind: "clip" | "highlight", by: string, day: number, hour: number, minute: number, len: string, views: number, status: string];

const ROWS: Row[] = [
  ["c1", "Tijme falls off the same ledge four times in a row", "It Takes Two", "clip", "pixelpanda_", 21, 21, 14, "0:28", 18420, "published"],
  ["c2", "The scream that woke the neighbours", "Phasmophobia", "clip", "NachtUil", 26, 21, 40, "0:19", 12980, "published"],
  ["c3", "Jester pops, everyone dies, nobody learns", "Lethal Company", "clip", "GG_Wessel", 22, 22, 5, "0:42", 9870, "published"],
  ["c4", "1v4 clutch on Ascent (then thrown next round)", "Valorant", "clip", "Dutchie_Dex", 24, 21, 2, "0:35", 6240, "published"],
  ["c5", "Full highlight: Quota or divorce", "Lethal Company", "highlight", "TroubleCouple", 23, 11, 0, "14:52", 3410, "published"],
  ["c6", "Who left the van door open?!", "Phasmophobia", "clip", "LunaByte", 26, 22, 31, "0:24", 2870, "processing"],
  ["c7", "Creeper ruins the wedding chapel", "Minecraft", "clip", "mossyknight", 19, 21, 48, "0:31", 8130, "published"],
  ["c8", "Highlight: snow globe chapter, best moments", "It Takes Two", "highlight", "TroubleCouple", 22, 10, 0, "18:07", 2950, "published"],
  ["c9", "Wedding planning Q&A: the proposal story", "Just Chatting", "highlight", "TroubleCouple", 15, 12, 0, "22:40", 5620, "published"],
  ["c10", "Democracy has been spread (onto each other)", "Helldivers 2", "clip", "kaasbaas", 15, 21, 12, "0:38", 7410, "published"],
  ["c12", "Rank-up moment: Platinum 3!", "Valorant", "clip", "zoe_plays", 17, 22, 4, "0:22", 3990, "published"],
  ["c13", "Highlight: nightmare difficulty, no flashlights", "Phasmophobia", "highlight", "TroubleCouple", 27, 10, 0, "16:21", 0, "draft"],
  ["c14", "Loot goblin speedrun to the ship", "Lethal Company", "clip", "frikandelfanaat", 8, 21, 30, "0:33", 6650, "published"],
  ["c15", '"I can fix him" (she could not fix him)', "It Takes Two", "clip", "NachtUil", 7, 21, 20, "0:17", 11240, "published"],
  ["c16", "Duo queue argument, fully subtitled", "Valorant", "clip", "pixelpanda_", 24, 22, 40, "0:46", 1780, "processing"],
];

const seconds = (len: string) => len.split(":").reduce((t, part) => t * 60 + Number(part), 0);

const CLIPS = ROWS.map(([id, title, game, kind, by, day, hour, minute, len, views, status]) => ({
  id,
  kind,
  title,
  game,
  creatorName: by,
  createdAt: new Date(Date.UTC(2026, 10, day, hour - 1, minute)).toISOString(),
  durationSec: seconds(len),
  views,
  viewsFirst24h: views,
  status,
  thumbnailUrl: "",
  url: `https://clips.twitch.tv/${id}`,
  streamId: null,
})).sort((a, b) => b.createdAt.localeCompare(a.createdAt));

export const PROTOTYPE_CLIP_PAGE = {
  items: CLIPS,
  page: 1,
  totalPages: 1,
  total: CLIPS.length,
  matching: CLIPS.length,
  facets: {
    all: CLIPS.length,
    clips: CLIPS.filter((c) => c.kind === "clip").length,
    highlights: CLIPS.filter((c) => c.kind === "highlight").length,
    games: [...new Set(CLIPS.map((c) => c.game))].sort(),
    totalViews: CLIPS.reduce((t, c) => t + c.views, 0),
  },
};
