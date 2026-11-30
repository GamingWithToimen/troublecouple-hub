import { GameArt } from "../../components/media/GameArt";
import { Badge } from "../../components/ui/Badge";
import { Button } from "../../components/ui/Button";
import { Icon } from "../../components/ui/Icon";
import { ft, rel, until } from "../streams/format";
import type { SessionCard } from "./api";
import { AUDIENCE_LABELS, PLATFORM_LABELS } from "./format";
import { JoinButton } from "./JoinButton";
import { Slots } from "./SessionCard";

/** The next session, big (prototype P.sessions hero). */
export function SessionHero({ s, onOpen }: { s: SessionCard; onOpen: (id: string) => void }) {
  const at = new Date(s.startsAt);
  return (
    <section className="card hero">
      <div className="art">
        <div className="th">
          <GameArt game={s.game.name} seed={21} />
          <div className="ov" style={{ inset: "auto 22px 20px" }}>
            <span className="gname" style={{ fontSize: "clamp(26px,3.4cqw,40px)" }}>
              {s.game.name}
            </span>
          </div>
          <div className="tl" style={{ top: 18, left: 18 }}>
            <Badge status={s.shownStatus} style={{ background: "rgba(0,0,0,.6)" }} />
          </div>
        </div>
      </div>
      <div className="hb2">
        <span className="dim">{`Next session · ${rel(at)} at ${ft(at)}`}</span>
        <h3 style={{ fontSize: 24, letterSpacing: "-.02em" }}>{s.title}</h3>
        {s.notes && <p className="mut">{s.notes}</p>}
        <div className="meta">
          <span>
            <Icon name="monitor" size="sm" />
            {PLATFORM_LABELS[s.platform]}
          </span>
          {s.voice && (
            <span>
              <Icon name="vol" size="sm" />
              {`Voice: ${s.voice.name}`}
            </span>
          )}
          <span>
            <Icon name="lock" size="sm" />
            {AUDIENCE_LABELS[s.audience]}
          </span>
          <span>
            <Icon name="clock" size="sm" />
            {`Starts in ${until(at)}`}
          </span>
        </div>
        <Slots s={s} n={8} big />
        <div className="row">
          <JoinButton s={s} size="lg" />
          <Button size="lg" icon="users" iconSize="sm" onClick={() => onOpen(s.id)}>
            View players
          </Button>
        </div>
      </div>
    </section>
  );
}
