import { GameArt } from "../../components/media/GameArt";
import { AvatarStack } from "../../components/ui/Avatar";
import { Badge } from "../../components/ui/Badge";
import { Button } from "../../components/ui/Button";
import { Icon } from "../../components/ui/Icon";
import { dayLabel, relativeDay, shortTime } from "../../lib/format";

export interface SessionCardData {
  id: string;
  game: string;
  title: string;
  startsAt: Date;
  platform: string;
  maxPlayers: number;
  players: string[];
  waitlist?: string[];
  host: string;
  artSeed: number;
}

/** open / soon (< 12 h) / full, computed like the prototype's sStat(). */
export const sessionStatus = (s: SessionCardData, now: Date) =>
  s.players.length >= s.maxPlayers ? "full" : s.startsAt.getTime() - now.getTime() < 12 * 36e5 ? "soon" : "open";

export function JoinButton({ session, me, size }: { session: SessionCardData; me: string; size?: "sm" | "lg" }) {
  if (session.players.includes(me)) {
    return (
      <>
        <Badge status="ok">You&apos;re in</Badge>
        <Button variant="ghost" size={size}>Leave</Button>
      </>
    );
  }
  if (session.waitlist?.includes(me)) return <Button size={size}>Leave waitlist</Button>;
  if (session.players.length >= session.maxPlayers) return <Button size={size}>Join waitlist</Button>;
  return (
    <Button variant="primary" size={size} icon="plus">
      Join
    </Button>
  );
}

export function GameCard({ session, now, me }: { session: SessionCardData; now: Date; me: string }) {
  const status = sessionStatus(session, now);
  const rel = relativeDay(session.startsAt, now);
  const waiting = session.waitlist?.length ?? 0;
  return (
    <article className="card gcard">
      <button type="button" style={{ textAlign: "left", display: "block" }}>
        {/* Named by its content (badge, game) with this prefix; an aria-label would hide the visible text (axe). */}
        <span className="sr">Open {session.title}: </span>
        <div className="th">
          <GameArt game={session.game} seed={session.artSeed} />
          <div className="tl">
            <Badge status={status} style={{ background: "rgba(0,0,0,.6)" }} />
          </div>
          <div className="ov" style={{ inset: "auto 14px 12px" }}>
            <span className="gname">{session.game}</span>
          </div>
        </div>
      </button>
      <div className="gb">
        <h4>{session.title}</h4>
        <div className="meta">
          <span>
            <Icon name="cal" size="sm" />
            {rel === "Today" || rel === "Tomorrow" ? rel : dayLabel(session.startsAt)} · {shortTime(session.startsAt)}
          </span>
          <span>
            <Icon name="monitor" size="sm" />
            {session.platform}
          </span>
        </div>
        <div className="slots">
          <div className="row" style={{ justifyContent: "space-between" }}>
            <span className="mut" style={{ fontSize: 13 }}>
              <b style={{ color: "var(--ink)" }}>{session.players.length}</b> of {session.maxPlayers} players
              {waiting ? ` · ${waiting} waiting` : ""}
            </span>
            <AvatarStack names={session.players} />
          </div>
          <div className={status === "full" ? "bar full" : "bar"}>
            <i style={{ width: `${(session.players.length / session.maxPlayers) * 100}%` }} />
          </div>
        </div>
        <div className="gfoot">
          <span className="dim" style={{ fontSize: 13, marginRight: "auto" }}>
            Host: {session.host}
          </span>
          <JoinButton session={session} me={me} size="sm" />
        </div>
      </div>
    </article>
  );
}
