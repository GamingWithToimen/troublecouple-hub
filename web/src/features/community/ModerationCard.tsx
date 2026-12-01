import { Button } from "../../components/ui/Button";
import { Card, CardHeader } from "../../components/ui/Card";
import { EmptyState } from "../../components/ui/EmptyState";
import { useToast } from "../../components/ui/Toast";
import { ApiError } from "../../lib/api/client";
import { thousands } from "../../lib/format";
import { useEffect, useState } from "react";
import { HOLD_MINUTES, useModerationSummary, useQueue, useResolveQueue, type QueueItem } from "./api";

/** Moderation tiles and the AutoMod review queue (prototype modQueue). */
export function ModerationCard() {
  const tiles = useModerationSummary().data;
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const t = setInterval(() => setNow(Date.now()), 30_000);
    return () => clearInterval(t);
  }, []);
  // A hold Twitch already dropped leaves the list without waiting for the server.
  const queue = (useQueue().data ?? []).filter((q) => now - Date.parse(q.heldAt) < HOLD_MINUTES * 6e4);
  const resolve = useResolveQueue();
  const toast = useToast();
  const decide = (item: QueueItem, action: "allow" | "deny") =>
    resolve.mutate(
      { item, id: item.id, action },
      {
        onSuccess: ({ status }) =>
          toast(
            // The server answers with the item's current state; another moderator (or Twitch) may have decided first.
            status === "allowed" && action === "deny"
              ? { kind: "info", title: "Already allowed", body: `Someone else already allowed ${item.author}'s message.` }
              : status === "denied" && action === "allow"
                ? { kind: "info", title: "Already denied", body: `Someone else already denied ${item.author}'s message.` }
                : status === "expired"
                  ? { kind: "info", title: "This message expired on Twitch", body: "Twitch only holds messages for a few minutes." }
                  : action === "allow"
              ? { kind: "ok", title: "Message allowed", body: `${item.author}'s message is now visible in chat.` }
              : { kind: "info", title: "Message denied", body: `${item.author} was timed out for 10 minutes.` },
          ),
        onError: (e) =>
          toast({ kind: "err", title: e instanceof ApiError && e.status === 409 ? e.title : "Could not reach Twitch", body: e instanceof ApiError && e.status === 409 ? "" : e.message }),
      },
    );
  return (
    <Card aria-label="Moderation">
      <CardHeader title="Moderation" subtitle="This week across Twitch chat and Discord" />
      <div className="g c3" style={{ gap: 10, marginBottom: 16 }}>
        {(
          [
            ["Timeouts", tiles?.timeouts],
            ["Bans", tiles?.bans],
            ["AutoMod holds", tiles?.automodHolds],
          ] as const
        ).map(([label, value]) => (
          <div key={label} style={{ background: "var(--s2)", borderRadius: 10, padding: "10px 12px" }}>
            <div className="dim" style={{ fontSize: 12 }}>
              {label}
            </div>
            <b style={{ fontFamily: "var(--fd)", fontSize: 20 }}>{value === undefined ? "—" : thousands(value)}</b>
          </div>
        ))}
      </div>
      <div className="lbl" style={{ marginBottom: 8 }}>
        Held for review <span className="bd warn" style={{ marginLeft: 6 }}>{queue.length}</span>
      </div>
      {queue.length === 0 ? (
        <EmptyState icon="check" title="Queue is clear" className="sm">
          Nice. AutoMod will hold new messages here.
        </EmptyState>
      ) : (
        <div>
          {queue.map((q) => (
          <div key={q.id} className="li">
            <div className="tx">
              <b>{q.author}</b>
              <span style={{ color: "var(--ink2)", whiteSpace: "normal" }}>"{q.text}"</span>
              <br />
              <span className="bd warn" style={{ marginTop: 4 }}>
                {q.reason}
              </span>
            </div>
            <div className="row" style={{ gap: 6, flexWrap: "nowrap" }}>
              <Button size="sm" className="icon ok" icon="check" label="Allow message" data-tip="Allow" onClick={() => decide(q, "allow")} />
              <Button size="sm" className="icon dng" icon="x" label="Deny message" data-tip="Deny and time out" onClick={() => decide(q, "deny")} />
            </div>
          </div>
          ))}
        </div>
      )}
    </Card>
  );
}
