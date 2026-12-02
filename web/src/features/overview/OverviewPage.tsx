import type { ReactNode } from "react";
import { Link } from "react-router";
import { fmt, LineChart } from "../../components/data/LineChart";
import { GameArt } from "../../components/media/GameArt";
import { Alert } from "../../components/ui/Alert";
import { Badge } from "../../components/ui/Badge";
import { Button } from "../../components/ui/Button";
import { Card, CardHeader } from "../../components/ui/Card";
import { EmptyState } from "../../components/ui/EmptyState";
import { Icon, type IconName } from "../../components/ui/Icon";
import { LoadError } from "../../components/ui/LoadError";
import { Skeleton } from "../../components/ui/Skeleton";
import { useToast } from "../../components/ui/Toast";
import { ApiError } from "../../lib/api/client";
import { greeting } from "../../lib/greeting";
import { DiscordActivityCard } from "../discord/DiscordActivityCard";
import type { LiveStats } from "../../lib/realtime";
import { useLastStreams, useSummary, type Period } from "../analytics/api";
import { useClips, useToReview } from "../clips/api";
import { ClipCard } from "../clips/ClipCard";
import { DEFAULT_FILTERS } from "../clips/filters";
import { useClipIt, useLive } from "../live/api";
import { categoryName, useUpcoming, type Stream } from "../streams/api";
import { durf, fd, ft, minutesSince, rel, until, zoned } from "../streams/format";
import { TwitchBanner } from "../streams/TwitchBanner";
import { useEvents, useQueueCount } from "../community/api";
import { EVENT_TYPE_LABELS } from "../community/EventsCard";
import { useWorkspace } from "../workspace/api";

const KPIS: [string, IconName, keyof Period, (v: number) => string][] = [
  ["Average viewers", "eye", "avgViewers", fmt],
  ["Followers gained", "heart", "followersGained", fmt],
  ["Peak viewers", "trend", "peakViewers", fmt],
  ["Hours streamed", "clock", "hoursStreamed", (v) => `${v.toFixed(1)}h`],
];

const pct = (a: number, b: number) => (b ? Math.round(((a - b) / b) * 100) : 0);
const average = (xs: number[]) => (xs.length ? xs.reduce((a, b) => a + b, 0) / xs.length : 0);

const QUICK_ACTIONS: [string, IconName, string][] = [
  ["Plan a session", "pad", "/sessions?new=1"],
  ["Announce on Discord", "discord", "?announce=1"],
  ["Review clips", "scissors", "/clips"],
  ["Held messages", "shield", "/community"],
];

const CardLink = ({ to, children }: { to: string; children: ReactNode }) => (
  <Link className="linkish" to={to}>
    {children}
    <Icon name="right" size="sm" />
  </Link>
);

/**
 * The Overview (dashboard) in the prototype's layout: the stream console (live or the next stream), the last 7 days
 * and the viewers of the last ten streams. Discord, clips and events keep their empty states until their phases.
 */
export function OverviewPage() {
  const workspace = useWorkspace();
  const ws = workspace.data;
  const channel = ws?.twitchChannelLogin ?? "troublecouple";
  const upcoming = useUpcoming();
  const next = upcoming.data?.find((s) => s.status === "scheduled");
  const liveQuery = useLive();
  const live = liveQuery.data;
  const isLive = live?.live === true;
  const toReview = useToReview();
  const held = useQueueCount();
  const heldUnknown = held.isError && !held.data;

  return (
    <>
      <div className="ph hello">
        <div className="tx">
          {workspace.isPending ? (
            <Skeleton style={{ height: 36, width: 320 }} />
          ) : (
            <h2>
              {greeting(new Date(), ws?.timeZone ?? "Europe/Amsterdam")}, {ws?.name ?? "TroubleCouple"}
            </h2>
          )}
          <p>
            {isLive
              ? `You are live. ${live.viewers.toLocaleString("en-US")} ${live.viewers === 1 ? "person is" : "people are"} watching. `
              : !live
              ? ""
              : next
              ? `Next stream ${rel(new Date(next.startsAt)).toLowerCase()} at ${ft(new Date(next.startsAt))}. `
              : upcoming.data
              ? "No stream planned yet. "
              : ""}
            <Waiting clips={toReview.data?.count} held={held.data?.count} />
          </p>
        </div>
        <div className="acts">
          {/* While live, Clip it is the one primary action (D35). */}
          <Link className={isLive ? "btn" : "btn pri"} to="/streams?new=1">
            <Icon name="plus" />
            Schedule stream
          </Link>
        </div>
      </div>

      <TwitchBanner />

      {workspace.isError && (
        <Alert
          tone="error"
          title="Could not load the workspace"
          action={
            <Button size="sm" onClick={() => void workspace.refetch()}>
              Try again
            </Button>
          }
        >
          {workspace.error instanceof ApiError ? workspace.error.title : "Unexpected error"}
          {workspace.error instanceof ApiError && workspace.error.detail ? ` · ${workspace.error.detail}` : ""}
        </Alert>
      )}

      <div className="g c84">
        {isLive ? (
          <LiveConsole live={live} channel={channel} held={held.data?.count} heldUnknown={heldUnknown} staleSince={liveQuery.isError ? liveQuery.dataUpdatedAt : null} />
        ) : upcoming.data && (live || (liveQuery.isError && next)) ? (
          <StreamConsole next={next} channel={channel} onRetryLive={live ? undefined : () => void liveQuery.refetch()} />
        ) : (
          <UnknownConsole
            channel={channel}
            offline={!!live}
            failed={live ? upcoming.isError : liveQuery.isError}
            onRetry={() => {
              if (!live) void liveQuery.refetch();
              if (!upcoming.data) void upcoming.refetch();
            }}
          />
        )}

        <Card aria-label="Last 7 days">
          <CardHeader title="Last 7 days" subtitle="Compared with the 7 days before" action={<CardLink to="/analytics">Analytics</CardLink>} />
          <WeekKpis />
          <div className="sep" />
          <h3 style={{ fontSize: 14, marginBottom: 10 }}>Quick actions</h3>
          <div className="qa">
            {QUICK_ACTIONS.map(([label, icon, to]) => (
              <Link key={label} to={to}>
                <span className="nico">
                  <Icon name={icon} size="sm" />
                </span>
                <span style={{ flex: 1 }}>{label}</span>
                {to === "/community" && <Count n={held.data?.count} failed={held.isError} what="held messages to review" name="Held messages" />}
                {to === "/clips" && <Count n={toReview.data?.count} failed={toReview.isError} what="clips to review" name="Clips to review" />}
              </Link>
            ))}
          </div>
        </Card>
      </div>

      <div className="g c84">
        <ViewersCard />
        <DiscordActivityCard />
      </div>

      <div className="g c84">
        <RecentClips />
        <UpcomingEvents />
      </div>
    </>
  );
}

/** A badge on a quick action. A count that could not be loaded is a dash, never an absent zero. */
function Count({ n, failed, what, name }: { n: number | undefined; failed: boolean; what: string; name: string }) {
  if (n === undefined) {
    return failed ? (
      <b className="ct" role="img" aria-label={`${name}: could not load`}>
        –
      </b>
    ) : null;
  }
  return n > 0 ? (
    <b className="ct" aria-label={`${n} ${what}`}>
      {n}
    </b>
  ) : null;
}

/** The prototype's greeting: what is waiting for the team, each count a link. Says nothing it does not know. */
function Waiting({ clips, held }: { clips: number | undefined; held: number | undefined }) {
  const parts: ReactNode[] = [];
  if (clips) {
    parts.push(
      <Link key="clips" className="waiting" to="/clips?status=processing">
        {clips} {clips === 1 ? "clip" : "clips"}
      </Link>,
    );
  }
  if (held) {
    parts.push(
      <Link key="held" className="waiting" to="/community">
        {held} held chat {held === 1 ? "message" : "messages"}
      </Link>,
    );
  }
  if (parts.length === 0) return clips === 0 && held === 0 ? <>Nothing is waiting for you.</> : null;
  const one = (clips ?? 0) + (held ?? 0) === 1;
  return (
    <>
      {parts[0]}
      {parts.length > 1 && <> and {parts[1]}</>} {one ? "is" : "are"} waiting for you.
    </>
  );
}

const MON = ["JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC"];
const DAYS = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];

/** "Upcoming community events" (prototype evRow): the next four, with a date chip, weekday, time and type. */
function UpcomingEvents() {
  const query = useEvents();
  const events = (query.data ?? []).slice(0, 4);
  return (
    <Card>
      <CardHeader title="Upcoming community events" action={<CardLink to="/sessions">Sessions</CardLink>} />
      {!query.data ? (
        query.isError ? (
          <LoadError title="Could not load your events" onRetry={() => void query.refetch()} />
        ) : (
          <Skeleton style={{ height: 200 }} />
        )
      ) : events.length === 0 ? (
        <EmptyState icon="cal" title="No events planned">
          Community events and gaming sessions show up here.
        </EmptyState>
      ) : (
        events.map((e) => {
          const d = new Date(e.startsAt);
          const z = zoned(d);
          return (
            <div key={e.id} className="evt">
              <div className="date">
                <small>{MON[z.month]}</small>
                <b>{z.day}</b>
              </div>
              <div className="tx">
                <b>{e.name}</b>
                <span>{`${DAYS[z.weekday]} ${ft(d)} · ${EVENT_TYPE_LABELS[e.type]}`}</span>
              </div>
              <Icon name={e.type === "discord_event" ? "discord" : e.type === "gaming_session" ? "pad" : "cal"} size="sm" />
            </div>
          );
        })
      )}
    </Card>
  );
}

/** The console before its data is known: never "Offline" or "No stream planned" on a guess. */
function UnknownConsole({ channel, offline, failed, onRetry }: { channel: string; offline: boolean; failed: boolean; onRetry: () => void }) {
  return (
    <section className="card console" aria-label="Stream status" aria-busy={!failed}>
      <div className="art">
        <div className="th">
          <GameArt game="Variety" seed={3} />
        </div>
        <div className="liveband">
          <div className="row">
            {offline && (
              <Badge status="ended" style={{ background: "rgba(0,0,0,.55)", color: "#fff", borderColor: "transparent" }}>
                Offline
              </Badge>
            )}
          </div>
          <span className="pill" style={{ background: "rgba(0,0,0,.55)", color: "#fff", fontSize: 12, padding: "2px 8px", borderRadius: 6, fontWeight: 600, width: "fit-content" }}>
            twitch.tv/{channel}
          </span>
        </div>
      </div>
      <div className="cbody">
        {failed ? (
          <LoadError title={offline ? "Could not load your streams" : "Could not load the stream status"} onRetry={onRetry} />
        ) : (
          <>
            <Skeleton style={{ height: 18, width: 140 }} />
            <Skeleton style={{ height: 28, width: "80%" }} />
            <Skeleton style={{ height: 72 }} />
          </>
        )}
      </div>
    </section>
  );
}

/** The offline console (prototype overview): the next scheduled stream with a countdown, or how to plan one. */
function StreamConsole({ next, channel, onRetryLive }: { next: Stream | undefined; channel: string; /** Set when the hub does not know whether the channel is live. */ onRetryLive?: () => void }) {
  const start = next ? new Date(next.startsAt) : null;
  return (
    <section className="card console" aria-label="Stream status">
      <div className="art">
        <div className="th">
          <GameArt game={next ? categoryName(next) : "Variety"} seed={3} />
        </div>
        <div className="liveband">
          <div className="row">
            {!onRetryLive && (
              <Badge status="ended" style={{ background: "rgba(0,0,0,.55)", color: "#fff", borderColor: "transparent" }}>
                Offline
              </Badge>
            )}
          </div>
          <div>
            <div className="gname">{next ? categoryName(next) : "TroubleCouple"}</div>
            <span className="pill" style={{ background: "rgba(0,0,0,.55)", color: "#fff", fontSize: 12, padding: "2px 8px", borderRadius: 6, fontWeight: 600 }}>
              twitch.tv/{channel}
            </span>
          </div>
        </div>
      </div>
      {next && start ? (
        <div className="cbody">
          <div className="row" style={{ justifyContent: "space-between" }}>
            <span className="dim">
              Next stream · {rel(start)}, {fd(start)}
            </span>
            <Badge status="scheduled" />
          </div>
          <h3>{next.title}</h3>
          {onRetryLive && (
            <div className="stale" role="status">
              <Icon name="warn" size="sm" />
              Could not check whether you are live.
              <Button size="sm" variant="ghost" onClick={onRetryLive}>
                Try again
              </Button>
            </div>
          )}
          <div className="countdown">
            <span className="big">{until(start)}</span>
            <span className="mut">until go-live at {ft(start)}</span>
          </div>
          <div className="meta">
            <span>
              <Icon name="pad" size="sm" />
              {categoryName(next)}
            </span>
            <span>
              <Icon name="clock" size="sm" />
              {ft(start)} to {ft(new Date(start.getTime() + next.durationMin * 6e4))}
              <span className="dim"> · {durf(next.durationMin)}</span>
            </span>
            {next.postDiscordAlert && (
              <span>
                <Icon name="discord" size="sm" />
                Alert posts to #announcements
              </span>
            )}
          </div>
          {next.tags.length > 0 && (
            <div className="tags">
              {next.tags.map((t) => (
                <span className="tag" key={t}>
                  {t}
                </span>
              ))}
            </div>
          )}
          <div className="row" style={{ marginTop: "auto" }}>
            <Link className="btn" to={`/streams?stream=${next.id}&edit=1`}>
              <Icon name="edit" />
              Edit stream
            </Link>
          </div>
        </div>
      ) : (
        <div className="cbody">
          <span className="dim">Next stream</span>
          <h3>No stream planned yet</h3>
          <p className="mut">Plan your next stream in Stream Management. It shows here with a countdown to go-live, and on your Twitch schedule.</p>
          <div className="row" style={{ marginTop: "auto" }}>
            <Link className="btn" to="/streams?new=1">
              <Icon name="plus" />
              Schedule stream
            </Link>
          </div>
        </div>
      )}
    </section>
  );
}

/** The 7-day summary, each figure against the 7 days before (prototype "Last 7 days"). */
function WeekKpis() {
  const summary = useSummary("7d");
  const cur = summary.data?.current;
  const prev = summary.data?.previous;
  const none = cur && prev && cur.streams === 0 && prev.streams === 0;
  return (
    <>
    <div className="g c2 kpis" style={{ gap: "22px 18px" }}>
      {KPIS.map(([label, icon, key, format]) => (
        <div className="kpi" key={label}>
          <span className="lb">
            <Icon name={icon} size="sm" />
            {label}
          </span>
          {summary.isPending ? (
            <Skeleton style={{ height: 30, width: 80 }} />
          ) : !cur || !prev || none ? (
            <>
              <span className="v">–</span>
              <span className="dim" style={{ fontSize: 13 }}>
                {summary.isError ? "Could not load" : "No streams yet"}
              </span>
            </>
          ) : (
            <>
              <span className="v">{format(cur[key])}</span>
              {prev[key] ? (
                <span className={`dl ${cur[key] >= prev[key] ? "up" : "dn"}`}>
                  {cur[key] >= prev[key] ? "▲" : "▼"} {Math.abs(pct(cur[key], prev[key]))}%<span>vs {format(prev[key])}</span>
                </span>
              ) : (
                <span className="dim" style={{ fontSize: 13 }}>
                  {prev.streams ? `vs ${format(0)}` : "No streams the 7 days before"}
                </span>
              )}
            </>
          )}
        </div>
      ))}
    </div>
    {summary.isError && !summary.data && (
      <Button size="sm" style={{ marginTop: 14 }} onClick={() => void summary.refetch()}>
        Try again
      </Button>
    )}
    </>
  );
}

/** Average and peak viewers of the last ten streams; the title compares them with the ten before. */
function ViewersCard() {
  const points = useLastStreams(20);
  const all = points.data ?? [];
  const last = all.slice(-10);
  const before = all.slice(0, -10);
  const d = pct(average(last.map((p) => p.avg)), average(before.map((p) => p.avg)));
  const best = last.length ? last.reduce((b, p, i) => (p.avg > (last[b]?.avg ?? 0) ? i : b), 0) : -1;
  return (
    <Card>
      <CardHeader
        title={before.length ? `Viewers are ${d >= 0 ? "up" : "down"} ${Math.abs(d)}% over your last ten streams` : "Viewers over your last ten streams"}
        subtitle="Average and peak concurrent viewers per stream"
        action={
          last.length > 0 && (
            <div className="legend">
              <span>
                <i style={{ background: "var(--acc)" }} />
                Average
              </span>
              <span>
                <i className="ln" style={{ background: "var(--cyan)" }} />
                Peak
              </span>
            </div>
          )
        }
      />
      {points.isPending ? (
        <Skeleton style={{ height: 200 }} />
      ) : last.length ? (
        <LineChart
          ariaLabel="Line chart of average and peak viewers for the last ten streams"
          labels={last.map((p) => p.label)}
          tips={last.map((p) => p.tooltip)}
          series={[
            { name: "Average", data: last.map((p) => p.avg), color: "var(--acc)", area: true, dots: true },
            { name: "Peak", data: last.map((p) => p.peak), color: "var(--cyan)", width: 1.75, dashed: true },
          ]}
          note={best >= 0 ? { index: best, text: `Best: ${fmt(last[best]?.avg ?? 0)} avg` } : undefined}
        />
      ) : points.isError && !points.data ? (
        <LoadError title="Could not load your viewers" onRetry={() => void points.refetch()} />
      ) : (
        <EmptyState icon="chart" title="No streams yet">
          Twitch keeps no viewer history, so this chart starts with your first stream after Twitch is connected.
        </EmptyState>
      )}
    </Card>
  );
}

/** The console while live (prototype live state): viewers, chat per minute and new follows, pushed by liveStats. */
function LiveConsole({ live, channel, held, heldUnknown, staleSince }: { live: LiveStats; channel: string; held: number | undefined; heldUnknown: boolean; staleSince: number | null }) {
  const clipIt = useClipIt();
  const toast = useToast();
  const lastClip = clipIt.data;
  const onClip = () =>
    clipIt.mutate(undefined, {
      onSuccess: () => toast({ kind: "ok", title: "Clip made", body: "Twitch is processing it. It shows up in Content & Clips within a few minutes." }),
      onError: (e) => toast({ kind: "err", title: "Could not make the clip", body: e instanceof ApiError ? e.title : e.message }),
    });
  const game = live.categoryName ?? "Live on Twitch";
  const started = live.startedAt ? new Date(live.startedAt) : null;
  const elapsed = started ? minutesSince(started) : null;
  return (
    <section className="card console" aria-label="Stream status">
      <div className="art">
        <div className="th">
          <GameArt game={game} seed={3} />
        </div>
        <div className="liveband">
          <div className="row">
            <span className="bd live">Live</span>
            <span className="th">
              <span className="pill" aria-label={`${live.viewers} viewers`}>
                <Icon name="eye" size="sm" /> {live.viewers.toLocaleString("en-US")}
              </span>
            </span>
          </div>
          <div>
            <div className="gname">{game}</div>
            <span className="pill" style={{ background: "rgba(0,0,0,.55)", color: "#fff", fontSize: 12, padding: "2px 8px", borderRadius: 6, fontWeight: 600 }}>
              twitch.tv/{channel}
            </span>
          </div>
        </div>
      </div>
      <div className="cbody">
        <div className="row" style={{ justifyContent: "space-between" }}>
          <span className="dim">Live now{started ? ` · started ${ft(started)}` : ""}</span>
          <span className="bd live">Live</span>
        </div>
        <h3>{live.title ?? "Live on Twitch"}</h3>
        {staleSince !== null && (
          <p className="stale" role="status">
            <Icon name="warn" size="sm" />
            Not refreshing. Last update {ft(new Date(staleSince))}.
          </p>
        )}
        <div className="g c3" style={{ gap: 12 }}>
          {(
            [
              ["Viewers", live.viewers.toLocaleString("en-US")],
              ["Chat / min", live.chatPerMinute.toLocaleString("en-US")],
              ["New follows", `+${live.followsThisStream.toLocaleString("en-US")}`],
            ] as const
          ).map(([label, value]) => (
            <div className="kpi" key={label}>
              <span className="lb">{label}</span>
              <span className="v" style={{ fontSize: 24 }}>
                {value}
              </span>
            </div>
          ))}
        </div>
        <div className="meta">
          <span>
            <Icon name="pad" size="sm" />
            {game}
          </span>
          {started && elapsed !== null && (
            <span>
              <Icon name="clock" size="sm" />
              Since {ft(started)}
              <span className="dim"> · {durf(elapsed)}</span>
            </span>
          )}
        </div>
        <div className="row" style={{ marginTop: "auto", flexWrap: "wrap" }}>
          {/* Decision D29: not in the prototype; clips the last 30 seconds on Twitch. */}
          <Button variant="primary" icon="scissors" onClick={onClip} loading={clipIt.isPending}>
            Clip it
          </Button>
          {/* Decision D35: held messages are live work, so they sit next to Clip it. */}
          {(heldUnknown || (held ?? 0) > 0) && (
            <Link className="btn" to="/community">
              <Icon name="shield" />
              Review held ({heldUnknown ? "–" : held})
            </Link>
          )}
          {live.streamId && (
            <Link className="btn" to={`/streams?stream=${live.streamId}`}>
              <Icon name="radio" />
              Open stream
            </Link>
          )}
          {lastClip?.editUrl && (
            <a className="linkish" href={lastClip.editUrl} target="_blank" rel="noreferrer" aria-label="Edit the last clip on Twitch">
              Edit last clip
              <Icon name="right" size="sm" />
            </a>
          )}
        </div>
      </div>
    </section>
  );
}

const RECENT = { ...DEFAULT_FILTERS, status: "published" as const };

/** The four newest published clips (prototype Overview "Recent clips"). */
function RecentClips() {
  const query = useClips(RECENT);
  const clips = query.data?.items.slice(0, 4) ?? [];
  return (
    <Card>
      <CardHeader title="Recent clips" subtitle="Most recent published clips from your community" action={<CardLink to="/clips">All clips</CardLink>} />
      {!query.data ? (
        query.isError ? (
          <LoadError title="Could not load your clips" onRetry={() => void query.refetch()} />
        ) : (
          <Skeleton style={{ height: 200 }} />
        )
      ) : clips.length ? (
        <div className="mgrid" style={{ gridTemplateColumns: "repeat(auto-fill,minmax(180px,1fr))" }}>
          {clips.map((c) => (
            <ClipCard key={c.id} clip={c} to={`/clips?clip=${c.id}`} />
          ))}
        </div>
      ) : (
        <EmptyState icon="film" title="No clips yet">
          Clips your viewers make during streams will appear here automatically.
        </EmptyState>
      )}
    </Card>
  );
}
