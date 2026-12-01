import { useCallback } from "react";
import { useSearchParams } from "react-router";
import { Button } from "../../components/ui/Button";
import { EmptyState } from "../../components/ui/EmptyState";
import { Skeleton } from "../../components/ui/Skeleton";
import { Tabs } from "../../components/ui/Tabs";
import { useToast } from "../../components/ui/Toast";
import { useSession } from "../auth/api";
import { fd, ft } from "../streams/format";
import { useSessionDetail, useSessions, type SessionCard as Card, type SessionTab } from "./api";
import { PastSessions } from "./PastSessions";
import { ResultModal } from "./ResultModal";
import { SessionFormModal } from "./SessionFormModal";
import { SessionCard } from "./SessionCard";
import { SessionHero } from "./SessionHero";
import { SessionModal } from "./SessionModal";

const TABS: SessionTab[] = ["upcoming", "mine", "past"];

/**
 * Gaming sessions (prototype P.sessions): Upcoming with the next session as the hero, Joined by me, Past sessions.
 * The tab (?tab=) and the open session (?session=) live in the URL.
 */
export function SessionsPage({ onSchedule }: { onSchedule?: () => void }) {
  const [params, setParams] = useSearchParams();
  const tab: SessionTab = TABS.find((t) => t === params.get("tab")) ?? "upcoming";
  const upcoming = useSessions("upcoming");
  const mine = useSessions("mine");
  const past = useSessions("past");
  const selected = params.get("session");
  const editing = params.get("edit") === "1" && selected ? selected : null;
  const creating = params.get("new") === "1";
  const resultFor = params.get("result");
  const editDetail = useSessionDetail(editing);
  const me = useSession().data;
  const toast = useToast();
  const writer = !!me && (me.user.teamRole !== "moderator" || me.permissions.includes("sessions.write"));
  const canManage = (s: Card) => writer || s.host.id === me?.user.id;
  const update = useCallback(
    (change: Record<string, string | null>) =>
      setParams((p) => {
        const next = new URLSearchParams(p);
        for (const [k, v] of Object.entries(change)) {
          if (v === null) next.delete(k);
          else next.set(k, v);
        }
        return next;
      }),
    [setParams],
  );
  const openSession = (id: string) => update({ session: id });
  const closeSession = useCallback(() => update({ session: null }), [update]);
  const closeForm = useCallback(() => update({ new: null, edit: null, session: null }), [update]);
  const current = tab === "upcoming" ? upcoming : tab === "mine" ? mine : past;
  const list = current.data ?? [];

  return (
    <>
      <div className="ph">
        <div className="tx">
          <p>Play with your community. Sessions show up in Discord and players get a reminder 30 minutes before start.</p>
        </div>
        <div className="acts">
          <Button variant="primary" icon="plus" onClick={onSchedule ?? (() => update({ new: "1", edit: null, session: null }))}>
            Schedule session
          </Button>
        </div>
      </div>
      <Tabs<SessionTab>
        value={tab}
        onChange={(t) => update({ tab: t === "upcoming" ? null : t })}
        tabs={[
          { value: "upcoming", label: "Upcoming", count: upcoming.data?.length },
          { value: "mine", label: "Joined by me", count: mine.data?.length },
          { value: "past", label: "Past sessions", count: past.data?.length },
        ]}
      />
      {current.isPending ? (
        <Skeleton style={{ height: 320 }} />
      ) : tab === "past" ? (
        <PastSessions
          sessions={list}
          action={(p) =>
            p.status !== "cancelled" && canManage(p) ? (
              <Button size="sm" onClick={() => update({ result: p.id })}>
                Add result
              </Button>
            ) : null
          }
        />
      ) : list.length === 0 ? (
        tab === "mine" ? (
          <section className="card empty">
            <EmptyState icon="pad" title="You have not joined any sessions yet">
              Pick a session from Upcoming, or schedule your own and invite the Clubhouse.
            </EmptyState>
            <Button variant="primary" onClick={() => update({ tab: null })}>
              Browse sessions
            </Button>
          </section>
        ) : (
          <section className="card empty">
            <EmptyState icon="pad" title="No sessions planned">
              Schedule a session and it shows up here and in Discord.
            </EmptyState>
          </section>
        )
      ) : tab === "upcoming" ? (
        <>
          {list[0] && <SessionHero s={list[0]} onOpen={openSession} />}
          {list.length > 1 && (
            <div className="g c3">
              {list.slice(1).map((s, i) => (
                <SessionCard key={s.id} s={s} seed={i + 22} onOpen={openSession} />
              ))}
            </div>
          )}
        </>
      ) : (
        <div className="g c3">
          {list.map((s, i) => (
            <SessionCard key={s.id} s={s} seed={i + 22} onOpen={openSession} />
          ))}
        </div>
      )}
      {selected && !editing && (
        <SessionModal
          id={selected}
          onClose={closeSession}
          onEdit={me && (writer || (upcoming.data ?? []).concat(mine.data ?? []).some((s) => s.id === selected && s.host.id === me.user.id)) ? () => update({ edit: "1" }) : undefined}
        />
      )}
      {(creating || (editing && editDetail.data)) && (
        <SessionFormModal
          key={editing ?? "new"}
          existing={editing ? editDetail.data : undefined}
          now={new Date()}
          onClose={closeForm}
          onSaved={(s, created, channel) => {
            closeForm();
            const at = new Date(s.startsAt);
            toast(
              created
                ? { kind: "ok", title: "Session scheduled", body: `${s.game.name} · ${fd(at)} at ${ft(at)} · ${channel === null ? "Discord is not connected" : channel ? `posted in #${channel}` : "posted in Discord"}` }
                : { kind: "ok", title: "Session saved", body: s.title },
            );
          }}
          onCancelled={(s) => {
            closeForm();
            toast({ kind: "info", title: "Session cancelled", body: s.title });
          }}
        />
      )}
      {resultFor && (
        <ResultModal
          id={resultFor}
          onClose={() => update({ result: null })}
          onSaved={(s) => {
            update({ result: null });
            toast({ kind: "ok", title: "Result saved", body: s.title });
          }}
        />
      )}
    </>
  );
}
