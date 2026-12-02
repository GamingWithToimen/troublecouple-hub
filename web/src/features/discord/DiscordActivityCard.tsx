import { Link } from "react-router";
import { fmt, LineChart } from "../../components/data/LineChart";
import { Card, CardHeader } from "../../components/ui/Card";
import { Icon } from "../../components/ui/Icon";
import { LoadError } from "../../components/ui/LoadError";
import { Skeleton } from "../../components/ui/Skeleton";
import { useDiscordActivity, useDiscordChannels, useDiscordConnected } from "./api";

const MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

/** Overview "Discord activity" (prototype): online now, messages today, 14 days of messages and the busiest channels. */
export function DiscordActivityCard() {
  const connected = useDiscordConnected();
  const query = useDiscordActivity(connected);
  const activity = query.data;
  const groups = useDiscordChannels(connected).data;
  const top = (groups ?? [])
    .filter((g) => !g.voice)
    .flatMap((g) => g.channels)
    .sort((a, b) => b.messagesToday - a.messagesToday)
    .slice(0, 3);

  return (
    <Card>
      <CardHeader
        title="Discord activity"
        subtitle="TroubleCouple Clubhouse"
        action={
          <Link className="linkish" to="/discord">
            Manage
            <Icon name="right" size="sm" />
          </Link>
        }
      />
      {!connected ? (
        <div className="empty" style={{ padding: "24px 8px" }}>
          <span className="eic" style={{ background: "rgba(88,101,242,.16)", color: "#9aa3ff", borderColor: "rgba(88,101,242,.35)" }}>
            <Icon name="discord" size="lg" />
          </span>
          <h4>Discord is not connected</h4>
          <p style={{ fontSize: 13 }}>Connect your server to see activity here.</p>
          <Link className="btn discord sm" to="/settings/integrations?discord=start">
            Connect Discord
          </Link>
        </div>
      ) : !activity ? (
        query.isError ? (
          <LoadError title="Could not load Discord activity" onRetry={() => void query.refetch()} />
        ) : (
          <Skeleton style={{ height: 240 }} />
        )
      ) : (
        <>
          <div className="row" style={{ gap: 24, marginBottom: 14 }}>
            <div className="kpi">
              <span className="lb">
                <span className="pulse" />
                Online now
              </span>
              <span className="v" style={{ fontSize: 24 }}>
                {fmt(activity.online)}
              </span>
            </div>
            <div className="kpi">
              <span className="lb">Messages today</span>
              <span className="v" style={{ fontSize: 24 }}>
                {fmt(activity.messagesToday)}
              </span>
            </div>
          </div>
          <LineChart
            ariaLabel="Bar chart of Discord messages per day, last 14 days"
            labels={activity.days.map((d) => String(Number(d.date.slice(8))))}
            tips={activity.days.map((d) => `${Number(d.date.slice(8))} ${MONTHS[Number(d.date.slice(5, 7)) - 1] ?? ""}`)}
            series={[{ name: "Messages", data: activity.days.map((d) => d.messages), color: "#5865f2", bar: true }]}
            yWidth={34}
            size="h200"
          />
          <div className="sep" />
          {top.map((c) => (
            <div key={c.id} className="chan" style={{ padding: "6px 0" }}>
              <Icon name="hash" size="sm" />
              <b>{c.name}</b>
              <span className="act">
                <i style={{ width: `${c.share}%` }} />
              </span>
              <small className="num">{fmt(c.messagesToday)}</small>
            </div>
          ))}
        </>
      )}
    </Card>
  );
}
