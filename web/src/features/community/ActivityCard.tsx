import { Card, CardHeader } from "../../components/ui/Card";
import { EmptyState } from "../../components/ui/EmptyState";
import { Icon, type IconName } from "../../components/ui/Icon";
import { useActivity, type Activity } from "./api";
import { ago } from "./format";

/** Prototype activity icons and colours per type. */
const LOOK: Record<Activity["type"], [IconName, string]> = {
  follow: ["heart", "#ff6b9a"],
  subscribe: ["star", "#f0abfc"],
  resubscribe: ["star", "#f0abfc"],
  gift_subs: ["gift", "#a78bfa"],
  raid: ["zap", "#38bdf8"],
  discord_join: ["discord", "#8c96ff"],
};

/** "Recent activity" with the actor's name in bold, as in the prototype. */
export function ActivityCard() {
  const items = useActivity().data ?? [];
  const now = new Date();
  return (
    <Card>
      <CardHeader title="Recent activity" action={<span className="bd online d">Live feed</span>} />
      {items.length === 0 ? (
        <EmptyState icon="heart" title="No activity yet">
          Follows, subs, raids and Discord joins show up here as they happen.
        </EmptyState>
      ) : (
        items.map((a) => {
          const [icon, color] = LOOK[a.type] ?? ["heart", "#ff6b9a"];
          const rest = a.text.startsWith(a.actor) ? a.text.slice(a.actor.length) : ` ${a.text}`;
          return (
            <div key={a.id} className="li">
              <span className="nico" style={{ color, background: `color-mix(in srgb,${color} 16%,transparent)` }}>
                <Icon name={icon} size="sm" />
              </span>
              <div className="tx">
                <span style={{ color: "var(--ink)", fontSize: 14 }}>
                  <b>{a.actor}</b>
                  {rest}
                </span>
                <br />
                <span>{ago(a.at, now)}</span>
              </div>
            </div>
          );
        })
      )}
    </Card>
  );
}
