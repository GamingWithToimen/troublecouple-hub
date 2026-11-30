import { Link } from "react-router";
import { GameArt } from "../../components/media/GameArt";
import { Card, CardHeader } from "../../components/ui/Card";
import { EmptyState } from "../../components/ui/EmptyState";
import { Icon } from "../../components/ui/Icon";
import { fd, ft } from "../streams/format";
import { useEvents, type CommunityEventType } from "./api";

export const EVENT_TYPE_LABELS: Record<CommunityEventType, string> = {
  discord_event: "Discord event",
  stream_event: "Stream event",
  gaming_session: "Gaming session",
};

const ART = ["Minecraft", "Valorant", "Just Chatting", "Variety"];

/** "Community events": the next four, in the prototype's cards. */
export function EventsCard() {
  const events = (useEvents().data ?? []).slice(0, 4);
  return (
    <Card>
      <CardHeader
        title="Community events"
        action={
          <Link className="linkish" to="/sessions">
            Gaming sessions
            <Icon name="right" size="sm" />
          </Link>
        }
      />
      {events.length === 0 ? (
        <EmptyState icon="cal" title="No events planned">
          Create an event to put it here, and on Discord when it is a Discord event.
        </EmptyState>
      ) : (
        <div className="g c4" style={{ gap: 14 }}>
          {events.map((e, i) => (
            <div key={e.id} style={{ border: "1px solid var(--line)", borderRadius: 12, overflow: "hidden", background: "var(--s2)" }}>
              <div className="th" style={{ borderRadius: 0, aspectRatio: "3/1" }}>
                <GameArt game={ART[i] ?? "Variety"} seed={i + 40} />
              </div>
              <div style={{ padding: "12px 14px" }}>
                <span className="dim" style={{ fontSize: 13 }}>
                  {fd(new Date(e.startsAt))} · {ft(new Date(e.startsAt))}
                </span>
                <b style={{ display: "block", margin: "2px 0 6px" }}>{e.name}</b>
                <span className={`bd ${e.type === "discord_event" ? "blue" : e.type === "gaming_session" ? "acc" : "sub"}`}>{EVENT_TYPE_LABELS[e.type]}</span>
              </div>
            </div>
          ))}
        </div>
      )}
    </Card>
  );
}
