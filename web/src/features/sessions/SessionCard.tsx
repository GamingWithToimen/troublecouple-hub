import { GameArt } from "../../components/media/GameArt";
import { Avatar } from "../../components/ui/Avatar";
import { Badge } from "../../components/ui/Badge";
import { Icon } from "../../components/ui/Icon";
import { ft } from "../streams/format";
import type { SessionCard as Session } from "./api";
import { dayLabel, PLATFORM_LABELS } from "./format";
import { JoinButton } from "./JoinButton";

/** Prototype avStack: up to n avatars, then "+k". */
export function AvatarStack({ names, total, n = 5 }: { names: string[]; total: number; n?: number }) {
  return (
    <span className="avs">
      {names.slice(0, n).map((name, i) => (
        <Avatar key={`${name}-${i}`} name={name} size="xs" />
      ))}
      {total > n && <span className="av xs more">+{total - n}</span>}
    </span>
  );
}

/** "2 of 4 players · 1 waiting" plus the fill bar. */
export function Slots({ s, n = 5, big = false }: { s: Session; n?: number; big?: boolean }) {
  return (
    <div className="slots">
      <div className="row" style={{ justifyContent: "space-between" }}>
        {big ? (
          <span>
            <b>{s.joined}</b> <span className="mut">of {s.maxPlayers} players</span>
          </span>
        ) : (
          <span className="mut" style={{ fontSize: 13 }}>
            <b style={{ color: "var(--ink)" }}>{s.joined}</b> of {s.maxPlayers} players{s.waiting > 0 ? ` · ${s.waiting} waiting` : ""}
          </span>
        )}
        <AvatarStack names={s.players.map((p) => p.name)} total={s.joined} n={n} />
      </div>
      <div className={s.shownStatus === "full" ? "bar full" : "bar"}>
        <i style={{ width: `${Math.min(100, (s.joined / s.maxPlayers) * 100)}%` }} />
      </div>
    </div>
  );
}

/** Prototype gCard. */
export function SessionCard({ s, seed, onOpen }: { s: Session; seed: number; onOpen: (id: string) => void }) {
  const at = new Date(s.startsAt);
  return (
    <article className="card gcard">
      <button type="button" style={{ textAlign: "left", display: "block" }} onClick={() => onOpen(s.id)}>
        {/* Named by its content (badge, game) with this prefix; an aria-label would hide the visible text (axe). */}
        <span className="sr">Open {s.title}: </span>
        <div className="th">
          <GameArt game={s.game.name} seed={seed} />
          <div className="tl">
            <Badge status={s.shownStatus} style={{ background: "rgba(0,0,0,.6)" }} />
          </div>
          <div className="ov" style={{ inset: "auto 14px 12px" }}>
            <span className="gname">{s.game.name}</span>
          </div>
        </div>
      </button>
      <div className="gb">
        <h4>{s.title}</h4>
        <div className="meta">
          <span>
            <Icon name="cal" size="sm" />
            {dayLabel(at)} · {ft(at)}
          </span>
          <span>
            <Icon name="monitor" size="sm" />
            {PLATFORM_LABELS[s.platform]}
          </span>
        </div>
        <Slots s={s} />
        <div className="gfoot">
          <span className="dim" style={{ fontSize: 13, marginRight: "auto" }}>
            Host: {s.host.name}
          </span>
          <JoinButton s={s} size="sm" />
        </div>
      </div>
    </article>
  );
}
