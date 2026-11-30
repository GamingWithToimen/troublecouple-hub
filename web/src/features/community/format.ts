import { fd } from "../streams/format";
import { monthShort } from "../../lib/format";

/** Prototype "Last seen": Online, 12m ago, 2h ago, 3d ago, or a date. */
export function lastSeen(iso: string, online: boolean, now: Date = new Date()): string {
  if (online) return "Online";
  const minutes = Math.max(0, Math.floor((now.getTime() - Date.parse(iso)) / 6e4));
  if (minutes < 60) return `${Math.max(1, minutes)}m ago`;
  if (minutes < 24 * 60) return `${Math.floor(minutes / 60)}h ago`;
  if (minutes < 7 * 24 * 60) return `${Math.floor(minutes / (24 * 60))}d ago`;
  return fd(new Date(iso));
}

/** "Mar 2025" for the Since column. */
export const sinceLabel = (iso: string | null) => {
  if (!iso) return "—";
  const d = new Date(iso);
  return `${monthShort(d)} ${d.getFullYear()}`;
};

/** Prototype ago(): "12m ago", "3h ago", "2d ago". */
export function ago(iso: string, now: Date = new Date()): string {
  const m = Math.max(0, Math.round((now.getTime() - Date.parse(iso)) / 6e4));
  return m < 60 ? `${m}m ago` : m < 1440 ? `${Math.round(m / 60)}h ago` : `${Math.round(m / 1440)}d ago`;
}

/** "Applied on Twitch and Discord." when a Discord half was queued, otherwise "Applied on Twitch.". */
export const appliedOn = (r: { discord: boolean }) => (r.discord ? "Applied on Twitch and Discord." : "Applied on Twitch.");
