import { DAY_LONG, MONTH_LONG, fd, ft, rel, zoned } from "../streams/format";
import type { Audience, Platform } from "./api";

export const PLATFORM_LABELS: Record<Platform, string> = {
  pc: "PC",
  cross_play: "Cross-play",
  playstation: "PlayStation",
  xbox: "Xbox",
  switch: "Switch",
  browser: "Browser",
};

export const AUDIENCE_LABELS: Record<Audience, string> = {
  everyone: "Everyone",
  discord_members: "Discord members",
  subscribers: "Subscribers",
  vips_and_mods: "VIPs and mods",
};

/** Prototype gCard date: "Today", "Tomorrow", else "Sat 5 Dec". */
export const dayLabel = (d: Date, now: Date = new Date()) => {
  const r = rel(d, now);
  return r === "Today" || r === "Tomorrow" ? r : fd(d);
};

/** The modal line: "Saturday 28 November at 23:15". */
export const longWhen = (d: Date) => {
  const z = zoned(d);
  return `${DAY_LONG[z.weekday]} ${z.day} ${MONTH_LONG[z.month]} at ${ft(d)}`;
};
