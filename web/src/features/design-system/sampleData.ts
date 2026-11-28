import type { ClipCardData } from "../../components/media/MediaCard";
import type { SessionCardData } from "../sessions/GameCard";

// Sample data copied from the prototype so this page renders exactly like its #design-system page.
// The prototype's "now" is Sat 28 Nov 2026, 14:50.
export const DESIGN_SYSTEM_NOW = new Date(2026, 10, 28, 14, 50);

export const sampleClip: ClipCardData = {
  id: "c1",
  title: "Tijme falls off the same ledge four times in a row",
  game: "It Takes Two",
  kind: "clip",
  by: "pixelpanda_",
  createdAt: new Date(2026, 10, 21, 21, 14),
  length: "0:28",
  views: 18420,
  views24h: 11260,
  status: "published",
  artSeed: 12,
};

export const sampleSession: SessionCardData = {
  id: "g4",
  game: "Phasmophobia",
  title: "Ghost hunt with subs",
  startsAt: new Date(2026, 11, 4, 21),
  platform: "PC",
  maxPlayers: 4,
  players: ["Co-host", "zoe_plays"],
  host: "Co-host",
  artSeed: 24,
};
