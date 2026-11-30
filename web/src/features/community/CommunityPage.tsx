import { useCallback } from "react";
import { useSearchParams } from "react-router";
import { Button } from "../../components/ui/Button";
import { Icon, type IconName } from "../../components/ui/Icon";
import { thousands } from "../../lib/format";
import { useCommunitySummary } from "./api";
import { ActivityCard } from "./ActivityCard";
import { CreateEventModal } from "./CreateEventModal";
import { EventsCard } from "./EventsCard";
import { membersPath } from "./api";
import { MemberDrawer } from "./MemberDrawer";
import { MembersCard } from "./MembersCard";
import { ModerationCard } from "./ModerationCard";
import { parseMemberFilters } from "./filters";

/**
 * Community (prototype P.community): KPIs, members, the AutoMod queue, activity and community events.
 * ?member=id opens the member drawer and ?event=new the Create event modal, so both can be linked to.
 */
export function CommunityPage() {
  const [params, setParams] = useSearchParams();
  const filters = parseMemberFilters(params);
  const memberId = params.get("member");
  const without = useCallback(
    (key: string) =>
      setParams(
        (p) => {
          const next = new URLSearchParams(p);
          next.delete(key);
          return next;
        },
        { replace: true },
      ),
    [setParams],
  );
  const closeMember = useCallback(() => {
    without("member");
    // Focus goes back to the member's row once the drawer is gone.
    requestAnimationFrame(() => document.querySelector<HTMLElement>(`[data-member="${memberId}"]`)?.focus());
  }, [without, memberId]);
  const closeEvent = useCallback(() => without("event"), [without]);
  const openEvent = () =>
    setParams((p) => {
      const next = new URLSearchParams(p);
      next.set("event", "new");
      return next;
    });
  const s = useCommunitySummary().data;
  const kpis: [string, string, string, IconName][] = [
    ["Followers", s ? thousands(s.followers.total) : "—", s ? `+${thousands(s.followers.thisMonth)} this month` : "", "users"],
    ["Active chatters (30d)", s ? thousands(s.activeChatters.total) : "—", s ? `+${thousands(s.activeChatters.newThisMonth)} new this month` : "", "msg"],
    ["Subscribers", s ? thousands(s.subscribers.total) : "—", s ? `+${thousands(s.subscribers.thisMonth)} this month` : "", "star"],
    ["Discord members", s ? (s.discord.connected ? thousands(s.discord.members) : "Not connected") : "—", s?.discord.connected ? `+${thousands(s.discord.thisWeek)} this week` : "", "discord"],
  ];
  return (
    <>
      <div className="ph">
        <div className="tx">
          <p>Everyone who follows, chats and plays with you across Twitch and Discord, in one list.</p>
        </div>
        <div className="acts">
          <a className="btn" href={membersPath({ ...filters, page: 1 }, "/api/members/export")} download="members.csv">
            <Icon name="copy" />
            Export list
          </a>
          <Button variant="primary" icon="plus" onClick={openEvent}>
            Create event
          </Button>
        </div>
      </div>
      <div className="g c4 kpis">
        {kpis.map(([label, value, delta, icon]) => (
          <div key={label} className="card kpi">
            <span className="lb">
              <Icon name={icon} size="sm" />
              {label}
            </span>
            <span className="v">{value}</span>
            {delta && <span className="dl up">{delta}</span>}
          </div>
        ))}
      </div>
      <div className="g c84" style={{ alignItems: "start" }}>
        <MembersCard filters={filters} />
        <div className="stackc">
          <ModerationCard />
          <ActivityCard />
        </div>
      </div>
      <EventsCard />
      {memberId && <MemberDrawer key={memberId} memberId={memberId} onClose={closeMember} />}
      {params.get("event") === "new" && <CreateEventModal onClose={closeEvent} />}
    </>
  );
}
