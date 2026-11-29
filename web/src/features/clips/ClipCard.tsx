import { useState, type ReactNode } from "react";
import { Link } from "react-router";
import { kf } from "../../components/data/LineChart";
import { GameArt } from "../../components/media/GameArt";
import { Badge, STATUS_LABELS } from "../../components/ui/Badge";
import { Icon } from "../../components/ui/Icon";
import { rel } from "../streams/format";
import type { Clip } from "./api";

export const seedOf = (id: string) => [...id].reduce((h, c) => (h * 31 + c.charCodeAt(0)) % 997, 0) + 11;

/** "0:28", "12:03" or "1:02:03", as the prototype shows clip lengths. */
export const clipLength = (sec: number) => {
  const h = Math.floor(sec / 3600);
  const m = Math.floor((sec % 3600) / 60);
  const s = String(sec % 60).padStart(2, "0");
  return h ? `${h}:${String(m).padStart(2, "0")}:${s}` : `${m}:${s}`;
};

export const byline = (c: Clip) =>
  c.kind === "clip" ? `Clipped by ${c.creatorName}` : c.kind === "upload" ? `Uploaded by ${c.creatorName}` : `Exported by ${c.creatorName}`;

export const KIND_LABEL: Record<Clip["kind"], string> = { clip: "Clip", highlight: "Highlight", upload: "Upload" };

const DARK = { background: "rgba(0,0,0,.6)" };

/** The thumbnail: Twitch's image over the game art, which stays when the image cannot load. */
export function ClipThumb({ clip, children }: { clip: Clip; children?: ReactNode }) {
  const [failed, setFailed] = useState(false);
  return (
    <div className="th">
      <GameArt game={clip.game ?? "Variety"} seed={seedOf(clip.id)} />
      {clip.thumbnailUrl && !failed && <img src={clip.thumbnailUrl} alt="" loading="lazy" onError={() => setFailed(true)} />}
      {children}
    </div>
  );
}

/**
 * Prototype clipCard, with D5's views in the first 24 h instead of likes and engagement. With `to` it is a link
 * (the Overview opens the clip on the Clips page); with `onOpen` a button.
 */
export function ClipCard({ clip: c, onOpen, to }: { clip: Clip; onOpen?: (c: Clip) => void; to?: string }) {
  const body = <ClipCardBody clip={c} />;
  return to ? (
    <Link className="media" to={to}>
      {body}
    </Link>
  ) : (
    <button type="button" className="media" onClick={() => onOpen?.(c)}>
      {body}
    </button>
  );
}

function ClipCardBody({ clip: c }: { clip: Clip }) {
  return (
    <>
      <ClipThumb clip={c}>
        <div className="tl">
          <Badge tone={c.kind === "upload" ? "acc" : c.kind} style={DARK}>
            {KIND_LABEL[c.kind]}
          </Badge>
          {/* As in the prototype's cards: the status word without the dot the Badge component adds. */}
          {c.status !== "published" && (
            <span className={`bd ${c.status}`} style={DARK}>
              {STATUS_LABELS[c.status]}
            </span>
          )}
        </div>
        <span className="play">
          <Icon name="play" />
        </span>
        <div className="ov">
          <span className="pill">{c.game ?? "Twitch"}</span>
          <span className="pill">{clipLength(c.durationSec)}</span>
        </div>
      </ClipThumb>
      <div className="mt">
        <b>{c.title}</b>
        <span>
          {byline(c)} · {rel(new Date(c.createdAt))}
        </span>
      </div>
      <div className="mstats">
        <span>
          <Icon name="eye" size="sm" />
          {kf(c.views)}
        </span>
        <span title="Views in the first 24 hours">
          <Icon name="trend" size="sm" />
          {kf(c.viewsFirst24h)} in 24 h
        </span>
      </div>
    </>
  );
}
