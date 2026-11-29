import type { ToastOptions } from "../../components/ui/Toast";
import type { NotificationPreferences } from "../settings/api";

export interface ClipsChanged {
  added: number;
  title: string | null;
  /** Null for a highlight. */
  creatorName: string | null;
}

/** The in-app "new clip" toast, when the user keeps new_clip / in-app on in Settings → Notifications. */
export function clipToast(p: ClipsChanged, prefs: NotificationPreferences | undefined): ToastOptions | null {
  const on = prefs?.events.find((e) => e.event === "new_clip")?.inApp ?? false;
  if (!on || p.added < 1) return null;
  if (p.added > 1) return { kind: "info", title: `${p.added} new clips`, body: "Review them in Content & Clips." };
  const who = p.creatorName ? ` · clipped by ${p.creatorName}` : "";
  return { kind: "info", title: "New clip", body: `${p.title ?? "A new clip"}${who}. Review it in Content & Clips.` };
}
