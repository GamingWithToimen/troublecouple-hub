import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { fmt } from "../../components/data/LineChart";
import { Alert } from "../../components/ui/Alert";
import { Button } from "../../components/ui/Button";
import { Icon } from "../../components/ui/Icon";
import { Modal } from "../../components/ui/Modal";
import { useToast } from "../../components/ui/Toast";
import { apiSend } from "../../lib/api/client";
import { useDiscordConnected } from "../discord/api";
import { fd, ft } from "../streams/format";
import { useClip, useDeleteClip, useSetClipStatus, type Clip, type ClipStatus } from "./api";
import { ClipThumb, byline, clipLength } from "./ClipCard";

const SETTABLE: [ClipStatus, string][] = [
  ["published", "Published"],
  ["draft", "Draft"],
  ["archived", "Archived"],
];

const DONE: Record<ClipStatus, string> = { published: "published", draft: "saved as draft", archived: "archived", processing: "back in review" };

/** Prototype clipModal: preview, D5 numbers, the review status (D6), Copy link; sharing waits for Discord. */
export function ClipModal({ id, onClose }: { id: string; onClose: () => void }) {
  const clip = useClip(id).data;
  if (!clip) return null;
  return <ClipModalBody clip={clip} onClose={onClose} />;
}

function ClipModalBody({ clip: c, onClose }: { clip: Clip; onClose: () => void }) {
  const toast = useToast();
  const setStatus = useSetClipStatus();
  const [confirming, setConfirming] = useState(false);
  const remove = useDeleteClip();
  const discordConnected = useDiscordConnected();
  const share = useMutation({ mutationFn: (id: string) => apiSend<{ channel: string }>("POST", `/api/clips/${id}/share`) });
  const [removing, setRemoving] = useState(false);
  const created = new Date(c.createdAt);
  const noun = c.kind === "clip" ? "Clip" : "Highlight";

  const apply = (status: ClipStatus) => {
    const before = c.status;
    const deletesOnTwitch = c.kind === "highlight" && status === "archived";
    // Processing is only set by sync (D6). A clip that was still in review has no Undo; a highlight that is about to be
    // deleted on Twitch always gets one, and goes back as a draft.
    const undoTo: ClipStatus | null = before !== "processing" ? before : deletesOnTwitch ? "draft" : null;
    setConfirming(false);
    setStatus.mutate(
      { id: c.id, status },
      {
        onSuccess: () =>
          toast({
            kind: "ok",
            title: `${noun} ${DONE[status]}`,
            body: deletesOnTwitch
              ? `It is deleted on Twitch in a few seconds unless you undo.${undoTo === "draft" && before === "processing" ? " Undo keeps it as a draft." : ""}`
              : undefined,
            undo: undoTo ? () => setStatus.mutate({ id: c.id, status: undoTo }) : undefined,
          }),
        onError: (e) => toast({ kind: "err", title: "Could not change the status", body: e.message }),
      },
    );
  };

  const choose = (status: ClipStatus) => {
    if (status === c.status) return;
    if (c.kind === "highlight" && status === "archived") setConfirming(true);
    else apply(status);
  };

  const removeUpload = () =>
    remove.mutate(c.id, {
      onSuccess: () => {
        toast({ kind: "ok", title: "Upload removed", body: "The clip and its file are gone from the hub." });
        onClose();
      },
      onError: (e) => {
        setRemoving(false);
        toast({ kind: "err", title: "Could not remove the upload", body: e.message });
      },
    });

  const copy = async () => {
    try {
      // An upload lives in the hub, so its link is the hub's own (it opens for signed-in team members).
      await navigator.clipboard.writeText(c.kind === "upload" ? new URL(c.url, window.location.origin).toString() : c.url);
      toast({ kind: "ok", title: "Link copied", body: "Paste it anywhere to share the clip." });
    } catch {
      toast({ kind: "err", title: "Could not copy the link", body: c.url });
    }
  };

  return (
    <Modal
      title={c.title}
      description={`${c.kind === "highlight" ? `Highlight exported by ${c.creatorName}` : byline(c)} · ${fd(created)} at ${ft(created)}`}
      onClose={onClose}
      footer={
        <>
          <Button variant="ghost" className="left" icon="link" iconSize="sm" onClick={() => void copy()}>
            Copy link
          </Button>
          {c.kind === "upload" && (
            <Button variant="ghost" icon="trash" iconSize="sm" onClick={() => setRemoving(true)} disabled={remove.isPending}>
              Remove
            </Button>
          )}
          <Button
            icon="discord"
            iconSize="sm"
            disabled={!discordConnected}
            title={discordConnected ? undefined : "Connect Discord to share clips"}
            loading={share.isPending}
            onClick={() =>
              share.mutate(c.id, {
                onSuccess: (r) => toast({ kind: "ok", title: "Shared to Discord", body: `TC Bot posted it in ${r.channel}.` }),
                onError: (e) => toast({ kind: "err", title: "Could not share to Discord", body: e.message }),
              })
            }
          >
            Share to Discord
          </Button>
          <Button variant="primary" onClick={onClose}>
            Done
          </Button>
        </>
      }
    >
      {c.kind === "upload" ? (
        // D31: the hub plays its own file; range requests let the player seek.
        <video controls preload="metadata" src={c.url} style={{ width: "100%", aspectRatio: "16/9", borderRadius: 12, background: "#000", marginBottom: 16 }} />
      ) : (
      <a href={c.url} target="_blank" rel="noreferrer" aria-label={`Watch ${c.title} on Twitch`} style={{ display: "block", marginBottom: 16 }}>
        <ClipThumb clip={c}>
          <span className="play" style={{ opacity: 1, width: 64, height: 64 }}>
            <Icon name="play" size="lg" />
          </span>
          <div className="ov">
            <span className="pill">{c.game ?? "Twitch"}</span>
            <span className="pill">{clipLength(c.durationSec)}</span>
          </div>
        </ClipThumb>
      </a>
      )}
      <div className="g c3" style={{ gap: 12, marginBottom: 16 }}>
        {(
          [
            ["Views", fmt(c.views)],
            ["First 24 h", fmt(c.viewsFirst24h)],
            ["Length", clipLength(c.durationSec)],
          ] as const
        ).map(([label, value]) => (
          <div key={label} style={{ background: "var(--s2)", borderRadius: 10, padding: "10px 12px" }}>
            <div className="dim" style={{ fontSize: 12 }}>
              {label}
            </div>
            <b style={{ fontFamily: "var(--fd)", fontSize: 20 }}>{value}</b>
          </div>
        ))}
      </div>
      <div className="fld">
        <label htmlFor="clip-status">Status</label>
        <select id="clip-status" className="sel" value={c.status} onChange={(e) => choose(e.target.value as ClipStatus)} disabled={setStatus.isPending}>
          {c.status === "processing" && (
            <option value="processing" disabled>
              Processing (new from Twitch)
            </option>
          )}
          {SETTABLE.map(([v, l]) => (
            <option key={v} value={v}>
              {l}
            </option>
          ))}
        </select>
      </div>
      {removing && (
        <Alert
          tone="warning"
          title="Remove this upload from the hub?"
          action={
            <div className="row" style={{ gap: 8 }}>
              <Button size="sm" variant="ghost" onClick={() => setRemoving(false)}>
                Keep it
              </Button>
              <Button size="sm" variant="danger" loading={remove.isPending} onClick={removeUpload}>
                Remove for good
              </Button>
            </div>
          }
        >
          The mp4 file is deleted too, so this cannot be undone. Keep a copy if you still need it.
        </Alert>
      )}
      {confirming && (
        <Alert
          tone="warning"
          title="Archive this highlight? It will be deleted on Twitch."
          action={
            <div className="row" style={{ gap: 8 }}>
              <Button size="sm" variant="ghost" onClick={() => setConfirming(false)}>
                Keep it
              </Button>
              <Button size="sm" variant="danger" onClick={() => apply("archived")}>
                Archive and delete on Twitch
              </Button>
            </div>
          }
        >
          You can undo for a few seconds after archiving. After that the highlight is gone from Twitch for good.
        </Alert>
      )}
    </Modal>
  );
}
