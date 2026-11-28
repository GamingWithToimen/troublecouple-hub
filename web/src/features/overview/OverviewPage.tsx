import type { ReactNode } from "react";
import { Link } from "react-router";
import { GameArt } from "../../components/media/GameArt";
import { Alert } from "../../components/ui/Alert";
import { Badge } from "../../components/ui/Badge";
import { Button } from "../../components/ui/Button";
import { Card, CardHeader } from "../../components/ui/Card";
import { EmptyState } from "../../components/ui/EmptyState";
import { Icon, type IconName } from "../../components/ui/Icon";
import { Skeleton } from "../../components/ui/Skeleton";
import { ApiError } from "../../lib/api/client";
import { greeting } from "../../lib/greeting";
import { categoryName, useUpcoming, type Stream } from "../streams/api";
import { durf, fd, ft, rel, until } from "../streams/format";
import { TwitchBanner } from "../streams/TwitchBanner";
import { useWorkspace } from "../workspace/api";

const KPIS: [string, IconName][] = [
  ["Average viewers", "eye"],
  ["Followers gained", "heart"],
  ["Peak viewers", "trend"],
  ["Hours streamed", "clock"],
];

const QUICK_ACTIONS: [string, IconName, string][] = [
  ["Plan a session", "pad", "/sessions"],
  ["Announce on Discord", "discord", "/discord"],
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
 * The Overview (dashboard) in the prototype's layout. Twitch and Discord are not connected yet, so every card shows
 * its empty state; the workspace (name, channel, time zone) comes from the API.
 */
export function OverviewPage() {
  const workspace = useWorkspace();
  const ws = workspace.data;
  const channel = ws?.twitchChannelLogin ?? "troublecouple";
  const next = useUpcoming().data?.find((s) => s.status === "scheduled");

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
            {next
              ? `Next stream ${rel(new Date(next.startsAt)).toLowerCase()} at ${ft(new Date(next.startsAt))}. Clips and community activity show up here as they arrive.`
              : "No stream planned yet. Your next stream, clips and community will show up here."}
          </p>
        </div>
        <div className="acts">
          <Link className="btn pri" to="/streams?new=1">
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
        <StreamConsole next={next} channel={channel} />

        <Card aria-label="Last 7 days">
          <CardHeader title="Last 7 days" subtitle="Compared with the 7 days before" action={<CardLink to="/analytics">Analytics</CardLink>} />
          <div className="g c2 kpis" style={{ gap: "22px 18px" }}>
            {KPIS.map(([label, icon]) => (
              <div className="kpi" key={label}>
                <span className="lb">
                  <Icon name={icon} size="sm" />
                  {label}
                </span>
                <span className="v">–</span>
                <span className="dim" style={{ fontSize: 13 }}>
                  No streams yet
                </span>
              </div>
            ))}
          </div>
          <div className="sep" />
          <h3 style={{ fontSize: 14, marginBottom: 10 }}>Quick actions</h3>
          <div className="qa">
            {QUICK_ACTIONS.map(([label, icon, to]) => (
              <Link key={label} to={to}>
                <span className="nico">
                  <Icon name={icon} size="sm" />
                </span>
                <span style={{ flex: 1 }}>{label}</span>
              </Link>
            ))}
          </div>
        </Card>
      </div>

      <div className="g c84">
        <Card>
          <CardHeader title="Viewers over your last ten streams" subtitle="Average and peak concurrent viewers per stream" />
          <EmptyState icon="chart" title="No streams yet">
            Twitch keeps no viewer history, so this chart starts with your first stream after Twitch is connected.
          </EmptyState>
        </Card>
        <Card>
          <CardHeader title="Discord activity" subtitle="TroubleCouple Clubhouse" action={<CardLink to="/discord">Manage</CardLink>} />
          <div className="empty" style={{ padding: "24px 8px" }}>
            <span className="eic" style={{ background: "rgba(88,101,242,.16)", color: "#9aa3ff", borderColor: "rgba(88,101,242,.35)" }}>
              <Icon name="discord" size="lg" />
            </span>
            <h4>Discord is not connected</h4>
            <p style={{ fontSize: 13 }}>Connect your server to see activity here.</p>
            <Link className="btn discord sm" to="/settings/integrations">
              Connect Discord
            </Link>
          </div>
        </Card>
      </div>

      <div className="g c84">
        <Card>
          <CardHeader title="Recent clips" subtitle="Most recent published clips from your community" action={<CardLink to="/clips">All clips</CardLink>} />
          <EmptyState icon="film" title="No clips yet">
            Clips your viewers make during streams will appear here automatically.
          </EmptyState>
        </Card>
        <Card>
          <CardHeader title="Upcoming community events" action={<CardLink to="/sessions">Sessions</CardLink>} />
          <EmptyState icon="cal" title="No events planned">
            Community events and gaming sessions show up here.
          </EmptyState>
        </Card>
      </div>
    </>
  );
}

/** The offline console (prototype overview): the next scheduled stream with a countdown, or how to plan one. */
function StreamConsole({ next, channel }: { next: Stream | undefined; channel: string }) {
  const start = next ? new Date(next.startsAt) : null;
  return (
    <section className="card console" aria-label="Stream status">
      <div className="art">
        <div className="th">
          <GameArt game={next ? categoryName(next) : "Variety"} seed={3} />
        </div>
        <div className="liveband">
          <div className="row">
            <Badge status="ended" style={{ background: "rgba(0,0,0,.55)", color: "#fff", borderColor: "transparent" }}>
              Offline
            </Badge>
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
