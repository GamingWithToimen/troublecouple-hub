import { Link } from "react-router";
import { fmt } from "../../components/data/LineChart";
import { GameArt } from "../../components/media/GameArt";
import { Badge } from "../../components/ui/Badge";
import { Button } from "../../components/ui/Button";
import { EmptyState } from "../../components/ui/EmptyState";
import { Icon } from "../../components/ui/Icon";
import { categoryName, type Stream } from "./api";
import { DAY_LONG, MONTH_LONG, durf, ft, zoned } from "./format";

interface StreamDetailProps {
  stream: Stream | undefined;
  onEdit: (s: Stream) => void;
  onDuplicate: (s: Stream) => void;
  onPublish: (s: Stream) => void;
  onRetrySync: (s: Stream) => void;
  /** D30: clip a moment from the Twitch recording of an ended stream. */
  onClipFromVod?: (s: Stream) => void;
  busy: boolean;
}

const seed = (id: string) => [...id].reduce((h, c) => (h * 31 + c.charCodeAt(0)) % 997, 0);

/** Where the latest change stands on Twitch (database.md §3.3 sync_status). */
function TwitchSync({ stream, onRetry, busy }: { stream: Stream; onRetry: () => void; busy: boolean }) {
  if (stream.status === "draft") return <span className="dim">Not on Twitch until published</span>;
  if (stream.status === "live") {
    return (
      <span className="row" style={{ gap: 6 }}>
        <Badge status="live" />
        Live on Twitch
      </span>
    );
  }
  if (stream.status === "ended") {
    return stream.twitchStreamId ? (
      <span className="row" style={{ gap: 6 }}>
        <Icon name="check" size="sm" />
        Streamed on Twitch
      </span>
    ) : (
      <span className="dim">No Twitch broadcast linked</span>
    );
  }
  switch (stream.syncStatus) {
    case "synced":
      return (
        <span className="row" style={{ gap: 6 }}>
          <Icon name="check" size="sm" />
          Synced to Twitch
        </span>
      );
    case "pending":
      return (
        <span className="row" style={{ gap: 6 }}>
          <Icon name="refresh" size="sm" />
          Waiting to sync
        </span>
      );
    case "failed":
      return (
        <span className="row" style={{ gap: 8, flexWrap: "wrap" }}>
          <span style={{ color: "var(--err)" }} title={stream.syncError ?? undefined}>
            Twitch sync failed{stream.syncError ? `: ${stream.syncError}` : ""}
          </span>
          <Button size="sm" icon="refresh" onClick={onRetry} disabled={busy}>
            Retry
          </Button>
        </span>
      );
    default:
      return <span className="dim">Not on Twitch</span>;
  }
}

export function StreamDetail({ stream: s, onEdit, onDuplicate, onPublish, onRetrySync, onClipFromVod, busy }: StreamDetailProps) {
  if (!s) {
    return (
      <EmptyState icon="radio" title="No stream selected">
        Pick a stream in the calendar or plan a new one.
      </EmptyState>
    );
  }

  const start = new Date(s.startsAt);
  const z = zoned(start);
  const past = s.status === "ended";
  return (
    <>
      <div className="th">
        <GameArt game={categoryName(s)} seed={seed(s.id) + 2} />
        <div className="ov">
          <span className="pill">{categoryName(s)}</span>
          <Badge status={s.status} />
        </div>
      </div>
      <h3 style={{ fontSize: 18, marginBottom: 14 }}>{s.title}</h3>
      <dl className="dl2">
        <dt>Category</dt>
        <dd>{categoryName(s)}</dd>
        <dt>Date</dt>
        <dd>
          {DAY_LONG[z.weekday]} {z.day} {MONTH_LONG[z.month]}
        </dd>
        <dt>Planned start</dt>
        <dd>
          {ft(start)} CET <span className="dim">· {durf(s.durationMin)}</span>
        </dd>
        <dt>Status</dt>
        <dd>
          <Badge status={s.status} />
          {s.status === "cancelled" && s.cancelReason && <span className="dim"> · {s.cancelReason}</span>}
        </dd>
        {past && s.stats ? (
          <>
            <dt>Average</dt>
            <dd className="num">{fmt(s.stats.avgViewers)} viewers</dd>
            <dt>Peak</dt>
            <dd className="num">{fmt(s.stats.peakViewers)} viewers</dd>
            <dt>Followers</dt>
            <dd className="num">+{s.stats.followersGained}</dd>
          </>
        ) : (
          !past && (
            <>
              <dt>Discord</dt>
              <dd>{s.status === "draft" ? <span className="dim">No alert until published</span> : s.postDiscordAlert ? "Go-live alert in #announcements" : <span className="dim">No go-live alert</span>}</dd>
            </>
          )
        )}
        {/* Not in the prototype: the sync status the roadmap asks for (marked so the visual check can skip it). */}
        <dt data-added="sync-status">Twitch</dt>
        <dd data-added="sync-status">
          <TwitchSync stream={s} onRetry={() => onRetrySync(s)} busy={busy} />
        </dd>
      </dl>
      {s.description && (
        <>
          <div className="sep" />
          <p className="mut">{s.description}</p>
        </>
      )}
      {s.tags.length > 0 && (
        <div className="tags" style={{ marginTop: 12 }}>
          {s.tags.map((t) => (
            <span className="tag" key={t}>
              {t}
            </span>
          ))}
        </div>
      )}
      <div className="row" style={{ marginTop: 18 }}>
        {past ? (
          <>
            <Button variant="primary" icon="edit" onClick={() => onEdit(s)}>
              Edit
            </Button>
            <Link className="btn" to="/analytics">
              <Icon name="chart" />
              View analytics
            </Link>
            <Button variant="ghost" icon="copy" onClick={() => onDuplicate(s)}>
              Duplicate
            </Button>
            {/* Not in the prototype: decision D30. */}
            {onClipFromVod && (
              <Button variant="ghost" icon="scissors" onClick={() => onClipFromVod(s)} data-added="clip-from-vod">
                Clip from VOD
              </Button>
            )}
          </>
        ) : s.status === "cancelled" ? (
          <Button icon="refresh" onClick={() => onDuplicate(s)}>
            Reschedule
          </Button>
        ) : (
          <>
            <Button variant="primary" icon="edit" onClick={() => onEdit(s)}>
              Edit
            </Button>
            <Button icon="copy" onClick={() => onDuplicate(s)}>
              Duplicate
            </Button>
            {s.status === "draft" && (
              <Button variant="confirm" icon="check" onClick={() => onPublish(s)} disabled={busy}>
                Publish
              </Button>
            )}
          </>
        )}
      </div>
    </>
  );
}
