import { compact, relativeDay } from "../../lib/format";
import { Badge } from "../ui/Badge";
import { Icon } from "../ui/Icon";
import { GameArt } from "./GameArt";

export interface ClipCardData {
  id: string;
  title: string;
  game: string;
  kind: "clip" | "highlight";
  by: string;
  createdAt: Date;
  length: string;
  views: number;
  /** Views in the first 24 hours (decision D5 replaces likes and engagement %). */
  views24h?: number;
  status: "published" | "processing" | "draft" | "archived";
  artSeed: number;
}

export function MediaCard({ clip, now, onOpen }: { clip: ClipCardData; now: Date; onOpen?: () => void }) {
  return (
    <button type="button" className="media" onClick={onOpen}>
      <div className="th">
        <GameArt game={clip.game} seed={clip.artSeed} />
        <div className="tl">
          <Badge tone={clip.kind} style={{ background: "rgba(0,0,0,.6)" }}>
            {clip.kind === "clip" ? "Clip" : "Highlight"}
          </Badge>
          {clip.status !== "published" && <Badge status={clip.status} style={{ background: "rgba(0,0,0,.6)" }} />}
        </div>
        <span className="play">
          <Icon name="play" />
        </span>
        <div className="ov">
          <span className="pill">{clip.game}</span>
          <span className="pill">{clip.length}</span>
        </div>
      </div>
      <div className="mt">
        <b>{clip.title}</b>
        <span>
          {clip.kind === "clip" ? `Clipped by ${clip.by}` : "Exported by TroubleCouple"} · {relativeDay(clip.createdAt, now)}
        </span>
      </div>
      <div className="mstats">
        <span>
          <Icon name="eye" size="sm" />
          {compact(clip.views)}
        </span>
        {clip.views24h !== undefined && (
          <span>
            <Icon name="clock" size="sm" />
            {compact(clip.views24h)} in first 24 h
          </span>
        )}
      </div>
    </button>
  );
}
