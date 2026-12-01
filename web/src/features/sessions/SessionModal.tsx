import { GameArt } from "../../components/media/GameArt";
import { Avatar } from "../../components/ui/Avatar";
import { Badge } from "../../components/ui/Badge";
import { Button } from "../../components/ui/Button";
import { Icon } from "../../components/ui/Icon";
import { Modal } from "../../components/ui/Modal";
import { Skeleton } from "../../components/ui/Skeleton";
import { useToast } from "../../components/ui/Toast";
import { useSessionDetail } from "./api";
import { AUDIENCE_LABELS, longWhen, PLATFORM_LABELS } from "./format";
import { JoinButton } from "./JoinButton";

/** Prototype sessionModal: who plays, the open slots, the waitlist, and the invite link. */
export function SessionModal({ id, onClose, onEdit }: { id: string; onClose: () => void; onEdit?: () => void }) {
  const s = useSessionDetail(id).data;
  const toast = useToast();
  if (!s) {
    return (
      <Modal title="Session" onClose={onClose}>
        <Skeleton style={{ height: 200 }} />
      </Modal>
    );
  }

  const line = [longWhen(new Date(s.startsAt)), PLATFORM_LABELS[s.platform], s.voice?.name].filter(Boolean).join(" · ");
  const open = Math.min(6, Math.max(0, s.maxPlayers - s.joined));
  return (
    <Modal
      title={s.title}
      description={line}
      onClose={onClose}
      footer={
        <>
          {s.discordUrl && (
            <Button
              variant="ghost"
              icon="link"
              iconSize="sm"
              className="left"
              onClick={() => {
                void navigator.clipboard?.writeText(s.discordUrl ?? "");
                toast({ kind: "ok", title: "Invite link copied", body: "Share it in Discord or Twitch chat." });
              }}
            >
              Copy invite
            </Button>
          )}
          {onEdit && s.status === "scheduled" && (
            <Button variant="ghost" icon="edit" iconSize="sm" onClick={onEdit}>
              Edit
            </Button>
          )}
          {s.status === "scheduled" && <JoinButton s={s} />}
        </>
      }
    >
      <div className="th" style={{ borderRadius: 12, aspectRatio: "3/1", marginBottom: 16 }}>
        <GameArt game={s.game.name} seed={20} />
        <div className="ov" style={{ inset: "auto 20px 14px" }}>
          <span className="gname">{s.game.name}</span>
          <Badge status={s.shownStatus} style={{ background: "rgba(0,0,0,.6)" }} />
        </div>
      </div>
      {s.notes && (
        <p className="mut" style={{ marginBottom: 16 }}>
          {s.notes}
        </p>
      )}
      <div className="row" style={{ justifyContent: "space-between", marginBottom: 10 }}>
        <span className="lbl">{`Players · ${s.joined} of ${s.maxPlayers}`}</span>
        <span className="dim" style={{ fontSize: 13 }}>
          {AUDIENCE_LABELS[s.audience]}
        </span>
      </div>
      <div className="g c2" style={{ gap: 8 }}>
        {s.playersAll.map((p) => (
          <div key={p.participantId} className="who" style={{ padding: "8px 10px", borderRadius: 10, background: "var(--s2)" }}>
            <Avatar name={p.name} size="sm" />
            <b>{p.name}</b>
            {p.host && (
              <Badge tone="acc" style={{ marginLeft: "auto" }}>
                Host
              </Badge>
            )}
            {p.me && !p.host && (
              <Badge status="ok" style={{ marginLeft: "auto" }}>
                You
              </Badge>
            )}
          </div>
        ))}
        {Array.from({ length: open }, (_, i) => (
          <div key={`open-${i}`} className="who" style={{ padding: "8px 10px", borderRadius: 10, border: "1px dashed var(--line2)", color: "var(--ink3)" }}>
            <span className="av sm" style={{ background: "var(--s3)", color: "var(--ink3)" }}>
              <Icon name="plus" size="sm" />
            </span>
            Open slot
          </div>
        ))}
      </div>
      {s.waitlist.length > 0 && (
        <>
          <div className="lbl" style={{ margin: "16px 0 8px" }}>
            Waitlist
          </div>
          <div className="row">
            {s.waitlist.map((w) => (
              <span key={w.participantId} className="tag">
                {w.name}
              </span>
            ))}
          </div>
        </>
      )}
    </Modal>
  );
}
