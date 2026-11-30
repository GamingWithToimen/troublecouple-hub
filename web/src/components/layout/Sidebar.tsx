import { NavLink } from "react-router";
import { NAV } from "../../app/navigation";
import { Icon } from "../ui/Icon";
import { useIntegrations } from "../../features/settings/api";
import { useToReview } from "../../features/clips/api";
import { useQueueCount } from "../../features/community/api";
import { useLive } from "../../features/live/api";
import { categoryName, useUpcoming } from "../../features/streams/api";
import { durf, fd, ft, minutesSince, rel } from "../../features/streams/format";
import { IntegrationStatusPill } from "./IntegrationBanner";

/** Nav badges only ever mean "needs your attention" (prototype counts()). */
function useNavCounts(): Record<string, [number, string]> {
  const upcoming = useUpcoming();
  const integrations = useIntegrations();
  const toReview = useToReview().data?.count ?? 0;
  const held = useQueueCount().data?.count ?? 0;
  const drafts = upcoming.data?.filter((s) => s.status === "draft").length ?? 0;
  const states = integrations.data ?? [];
  const attention = integrations.data
    ? states.filter((i) => i.state === "error").length + ["twitch", "discord"].filter((p) => states.find((i) => i.provider === p)?.state !== "connected").length
    : 0;
  return { "/streams": [drafts, "drafts to publish"], "/clips": [toReview, "clips to review"], "/community": [held, "held messages to review"], "/settings": [attention, "integrations need attention"] };
}

/** The sidebar card (prototype #nextcard): the live stream while live, otherwise the next planned stream. */
function NextCard() {
  const live = useLive().data;
  const next = useUpcoming().data?.[0];
  if (live?.live) {
    const minutes = live.startedAt ? minutesSince(new Date(live.startedAt)) : 0;
    return (
      <NavLink className="nextcard" to={live.streamId ? `/streams?stream=${live.streamId}` : "/"}>
        <span className="bd live">Live</span>
        <b>{live.title ?? "Live on Twitch"}</b>
        <span className="dim">
          {live.viewers.toLocaleString("en-US")} watching · {durf(minutes)}
        </span>
      </NavLink>
    );
  }
  if (!next) return null;
  const d = new Date(next.startsAt);
  const r = rel(d);
  return (
    <NavLink className="nextcard" to={`/streams?stream=${next.id}`}>
      <span className="dim">Next stream · {r === "Today" || r === "Tomorrow" ? r : fd(d)}</span>
      <b>{next.title}</b>
      <span className="dim">
        {ft(d)} · {categoryName(next)}
      </span>
    </NavLink>
  );
}

interface SidebarProps {
  collapsed: boolean;
  onToggleCollapsed: () => void;
}

/** Full sidebar, 76px icon rail (collapsed or ≤ 1100 px) or drawer (≤ 680 px); the CSS container queries pick the mode. */
export function Sidebar({ collapsed, onToggleCollapsed }: SidebarProps) {
  const counts = useNavCounts();
  const live = useLive().data?.live === true;
  const integrations = useIntegrations().data;
  const twitchConnected = integrations?.find((i) => i.provider === "twitch")?.state === "connected";
  const discordConnected = integrations?.find((i) => i.provider === "discord")?.state === "connected";
  return (
    <aside className="side" aria-label="Main navigation sidebar">
      <NavLink className="brand" to="/">
        <svg className="logo" aria-hidden="true">
          <use href="#logo" />
        </svg>
        <span className="bname">
          TroubleCouple<small>Creator hub</small>
        </span>
      </NavLink>
      <nav className="nav" aria-label="Main navigation">
        {NAV.map(({ group, items }) => (
          <div key={group || "top"} style={{ display: "contents" }}>
            {group && <div className="grp">{group}</div>}
            {items.map((item) => (
              <NavLink key={item.path} to={item.path} end={item.path === "/"} className={({ isActive }) => (isActive ? "ni on" : "ni")} data-label={item.label}>
                <Icon name={item.icon} />
                <span>{item.label}</span>
                {item.path === "/" && live ? (
                  <b className="ct live">LIVE</b>
                ) : (counts[item.path]?.[0] ?? 0) > 0 && (
                  <b className={item.path === "/settings" ? "ct warn" : "ct"} title={`${counts[item.path]?.[0]} ${counts[item.path]?.[1]}`} aria-label={`${counts[item.path]?.[0]} ${counts[item.path]?.[1]}`}>
                    {counts[item.path]?.[0]}
                  </b>
                )}
              </NavLink>
            ))}
          </div>
        ))}
      </nav>
      <div className="sfoot">
        <div className="istats" aria-label="Integration status">
          <IntegrationStatusPill name="Twitch" connected={twitchConnected} href="/settings/integrations" />
          <IntegrationStatusPill name="Discord" connected={discordConnected} href="/settings/integrations" />
        </div>
        <NextCard />
        <button type="button" className="collapse-btn" aria-label={collapsed ? "Expand sidebar" : "Collapse sidebar"} onClick={onToggleCollapsed}>
          <Icon name="panel" />
          <span>Collapse</span>
        </button>
      </div>
    </aside>
  );
}
