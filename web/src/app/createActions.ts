import type { IconName } from "../components/ui/Icon";

export interface CreateAction {
  label: string;
  icon: IconName;
  /** A path, or a query on the current page ("?announce=1"). */
  to: string;
  shortcut?: string;
  /** Not in the prototype: marked so the visual comparison can hide it. */
  added?: boolean;
}

/** The Create menu, the same in the top bar and on the phone. */
export const CREATE_ACTIONS: CreateAction[] = [
  { label: "Schedule a stream", icon: "radio", to: "/streams?new=1", shortcut: "S" },
  { label: "Plan a gaming session", icon: "pad", to: "/sessions?new=1", shortcut: "G" },
  { label: "Create community event", icon: "cal", to: "/community?event=new", added: true },
  { label: "Post Discord announcement", icon: "discord", to: "?announce=1" },
  { label: "Review new clips", icon: "scissors", to: "/clips" },
];
