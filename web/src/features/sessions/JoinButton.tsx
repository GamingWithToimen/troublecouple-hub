import { Badge } from "../../components/ui/Badge";
import { Button } from "../../components/ui/Button";
import { useToast } from "../../components/ui/Toast";
import { ApiError } from "../../lib/api/client";
import { ft } from "../streams/format";
import { useJoinSession, type SessionCard } from "./api";
import { dayLabel } from "./format";

/** Prototype joinBtn: You're in + Leave, Leave waitlist, Join waitlist, or Join; toasts with Undo (D16). */
export function JoinButton({ s, size }: { s: SessionCard; size?: "sm" | "lg" }) {
  const join = useJoinSession();
  const toast = useToast();
  const fail = (e: unknown) => toast({ kind: "err", title: "That didn't work", body: e instanceof ApiError ? (e.detail ?? e.title) : "Try again." });

  const doJoin = () =>
    join.mutate(
      { id: s.id, join: true },
      {
        onSuccess: (r) =>
          r.status === "waitlisted"
            ? toast({ kind: "info", title: "Added to the waitlist", body: `You are number ${r.position} for ${s.title}. We will DM you on Discord if a slot opens.` })
            : toast({
                kind: "ok",
                title: "You joined the session",
                body: `${s.game.name} · ${dayLabel(new Date(s.startsAt))} at ${ft(new Date(s.startsAt))}. Reminder 30 minutes before start.`,
                undo: () => join.mutate({ id: s.id, join: false }),
              }),
        onError: fail,
      },
    );
  const doLeave = () =>
    join.mutate(
      { id: s.id, join: false },
      { onSuccess: () => toast({ kind: "info", title: "You left the session", body: s.title, undo: () => join.mutate({ id: s.id, join: true }) }), onError: fail },
    );

  if (s.me === "joined") {
    return (
      <>
        <Badge status="ok">
          You're in
        </Badge>
        <Button variant="ghost" size={size} onClick={doLeave} disabled={join.isPending}>
          Leave
        </Button>
      </>
    );
  }

  if (s.me === "waitlisted") {
    return (
      <Button size={size} onClick={doLeave} disabled={join.isPending}>
        Leave waitlist
      </Button>
    );
  }

  return s.joined >= s.maxPlayers ? (
    <Button size={size} onClick={doJoin} disabled={join.isPending}>
      Join waitlist
    </Button>
  ) : (
    <Button variant="primary" size={size} icon="plus" iconSize="sm" onClick={doJoin} disabled={join.isPending}>
      Join
    </Button>
  );
}
