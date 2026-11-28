import { Link } from "react-router";
import { GameArt } from "../../components/media/GameArt";
import { Badge } from "../../components/ui/Badge";
import { Button } from "../../components/ui/Button";
import { Card, CardHeader } from "../../components/ui/Card";
import { EmptyState } from "../../components/ui/EmptyState";
import { Icon } from "../../components/ui/Icon";
import { Skeleton } from "../../components/ui/Skeleton";
import type { Stream } from "./api";
import { durf, fd, ft, rel } from "./format";

const seed = (id: string) => [...id].reduce((h, c) => (h * 31 + c.charCodeAt(0)) % 997, 0);

const onRowKey = (e: React.KeyboardEvent, run: () => void) => {
  if (e.key === "Enter" || e.key === " ") {
    e.preventDefault();
    run();
  }
};

export function UpcomingTable({ streams, onSelect, onEdit }: { streams: Stream[] | undefined; onSelect: (s: Stream) => void; onEdit: (s: Stream) => void }) {
  const drafts = streams?.filter((s) => s.status === "draft").length ?? 0;
  return (
    <Card>
      <CardHeader title="Upcoming streams" subtitle={streams ? `${streams.length} planned · ${drafts} drafts not yet visible on Twitch` : undefined} />
      {!streams ? (
        <Skeleton style={{ height: 120 }} />
      ) : streams.length === 0 ? (
        <EmptyState icon="radio" title="No streams planned">
          Create a stream to put it on your Twitch schedule.
        </EmptyState>
      ) : (
        <div className="tw">
          <table className="stack">
            <thead>
              <tr>
                <th>Stream</th>
                <th>Date</th>
                <th>Start</th>
                <th className="hide-m">Length</th>
                <th>Status</th>
                <th className="hide-m">Tags</th>
                <th className="r">
                  <span className="sr">Actions</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {streams.map((s) => {
                const d = new Date(s.startsAt);
                const r = rel(d);
                return (
                  <tr key={s.id} className="click" tabIndex={0} onClick={() => onSelect(s)} onKeyDown={(e) => onRowKey(e, () => onSelect(s))}>
                    <td>
                      <div className="who">
                        <div className="th" style={{ width: 64, flex: "none", borderRadius: 8 }}>
                          <GameArt game={s.category.name} seed={seed(s.id) + 2} />
                        </div>
                        <div style={{ minWidth: 0 }}>
                          <b style={{ display: "block", whiteSpace: "normal", lineHeight: 1.3 }}>{s.title}</b>
                          <span className="dim" style={{ fontSize: 13 }}>
                            {s.category.name}
                          </span>
                        </div>
                      </div>
                    </td>
                    <td className="nw">{r === "Today" || r === "Tomorrow" ? r : fd(d)}</td>
                    <td className="num">{ft(d)}</td>
                    <td className="hide-m nw">{durf(s.durationMin)}</td>
                    <td>
                      <Badge status={s.status} />
                    </td>
                    <td className="hide-m">
                      <div className="tags">
                        {s.tags.slice(0, 2).map((t) => (
                          <span className="tag" key={t}>
                            {t}
                          </span>
                        ))}
                        {s.tags.length > 2 && <span className="tag">+{s.tags.length - 2}</span>}
                      </div>
                    </td>
                    <td className="r">
                      <Button
                        size="sm"
                        variant="ghost"
                        icon="edit"
                        label="Edit stream"
                        onClick={(e) => {
                          e.stopPropagation();
                          onEdit(s);
                        }}
                      />
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </Card>
  );
}

export function PastTable({ streams, onSelect }: { streams: Stream[] | undefined; onSelect: (s: Stream) => void }) {
  return (
    <Card>
      <CardHeader
        title="Past streams"
        action={
          <Link className="linkish" to="/analytics">
            Open analytics
            <Icon name="right" size="sm" />
          </Link>
        }
      />
      {!streams ? (
        <Skeleton style={{ height: 120 }} />
      ) : streams.length === 0 ? (
        <EmptyState icon="clock" title="No past streams yet">
          Streams you planned in the hub show up here after they start.
        </EmptyState>
      ) : (
        <div className="tw">
          <table className="stack">
            <thead>
              <tr>
                <th>Stream</th>
                <th>Date</th>
                <th className="r">Avg</th>
                <th className="r">Peak</th>
                <th className="r">Followers</th>
                <th>Status</th>
              </tr>
            </thead>
            <tbody>
              {streams.map((s) => (
                <tr key={s.id} className="click" tabIndex={0} onClick={() => onSelect(s)} onKeyDown={(e) => onRowKey(e, () => onSelect(s))}>
                  <td>
                    <b>{s.title}</b>
                    <br />
                    <span className="dim" style={{ fontSize: 13 }}>
                      {s.category.name}
                    </span>
                  </td>
                  <td className="nw">{fd(new Date(s.startsAt))}</td>
                  <td className="r num">{s.stats ? s.stats.avgViewers.toLocaleString("en-US") : "–"}</td>
                  <td className="r num">{s.stats ? s.stats.peakViewers.toLocaleString("en-US") : "–"}</td>
                  <td className="r num">{s.stats ? `+${s.stats.followersGained}` : "–"}</td>
                  <td>
                    <Badge status={s.status} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </Card>
  );
}
