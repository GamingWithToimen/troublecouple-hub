import type { ReactNode } from "react";
import { GameArt } from "../../components/media/GameArt";
import { Avatar } from "../../components/ui/Avatar";
import { Card } from "../../components/ui/Card";
import { EmptyState } from "../../components/ui/EmptyState";
import { fd } from "../streams/format";
import type { SessionCard } from "./api";

/** Prototype past sessions table: Session, Date, Players, Result, MVP. */
export function PastSessions({ sessions, action }: { sessions: SessionCard[]; action?: (s: SessionCard) => ReactNode }) {
  if (sessions.length === 0) {
    return (
      <Card>
        <EmptyState icon="pad" title="No past sessions yet">
          Sessions you played show up here with their result and MVP.
        </EmptyState>
      </Card>
    );
  }

  return (
    <Card>
      <div className="tw">
        <table className="stack">
          <thead>
            <tr>
              <th>Session</th>
              <th>Date</th>
              <th className="r">Players</th>
              <th>Result</th>
              <th className="hide-m">MVP</th>
            </tr>
          </thead>
          <tbody>
            {sessions.map((p, i) => (
              <tr key={p.id}>
                <td>
                  <div className="who">
                    <div className="th" style={{ width: 72, flex: "none", borderRadius: 8 }}>
                      <GameArt game={p.game.name} seed={i + 60} />
                    </div>
                    <div>
                      <b style={{ display: "block" }}>{p.title}</b>
                      <span className="dim" style={{ fontSize: 13 }}>
                        {p.game.name}
                      </span>
                    </div>
                  </div>
                </td>
                <td className="nw">{fd(new Date(p.startsAt))}</td>
                <td className="r num">{`${p.joined}/${p.maxPlayers}`}</td>
                <td>{p.result ?? (action ? action(p) : "—")}</td>
                <td className="hide-m">
                  {p.mvp ? (
                    <div className="who">
                      <Avatar name={p.mvp.name} size="xs" />
                      {p.mvp.name}
                    </div>
                  ) : (
                    "—"
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Card>
  );
}
