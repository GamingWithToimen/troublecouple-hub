import type { CSSProperties, ReactNode } from "react";
import { cx } from "./cx";

export const STATUS_LABELS = {
  live: "Live",
  scheduled: "Scheduled",
  draft: "Draft",
  ended: "Ended",
  cancelled: "Cancelled",
  open: "Open",
  soon: "Starting soon",
  full: "Full",
  ok: "OK",
  published: "Published",
  processing: "Processing",
  archived: "Archived",
  connected: "Connected",
  disconnected: "Not connected",
  error: "Needs attention",
  unavailable: "Unavailable",
} as const;

export const ROLE_LABELS = { mod: "Moderator", vip: "VIP", sub: "Subscriber", follower: "Follower", banned: "Banned" } as const;

export type Status = keyof typeof STATUS_LABELS;
export type Role = keyof typeof ROLE_LABELS;

type BadgeProps = { children?: ReactNode; style?: CSSProperties } & (
  | { status: Status; role?: never; tone?: never }
  | { role: Role; status?: never; tone?: never }
  /** Content badges such as Clip / Highlight, or an accent badge. */
  | { tone: "clip" | "highlight" | "acc" | "blue"; status?: never; role?: never }
);

/** Status badges always pair a dot with a word, so state is never colour only. Role badges have no dot. */
export function Badge({ status, role, tone, children, style }: BadgeProps) {
  if (status) {
    return <span className={cx("bd", status, "d")} style={style}>{children ?? STATUS_LABELS[status]}</span>;
  }
  if (role) {
    return <span className={cx("bd", role)} style={style}>{children ?? ROLE_LABELS[role]}</span>;
  }
  return <span className={cx("bd", tone)} style={style}>{children}</span>;
}
