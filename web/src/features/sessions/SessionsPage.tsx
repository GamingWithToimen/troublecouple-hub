import { useCallback } from "react";
import { useSearchParams } from "react-router";
import { Button } from "../../components/ui/Button";
import { EmptyState } from "../../components/ui/EmptyState";
import { Skeleton } from "../../components/ui/Skeleton";
import { Tabs } from "../../components/ui/Tabs";
import { useSessions, type SessionTab } from "./api";
import { PastSessions } from "./PastSessions";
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
  const current = tab === "upcoming" ? upcoming : tab === "mine" ? mine : past;
  const list = current.data ?? [];

  return (
    <>
      <div className="ph">
        <div className="tx">
          <p>Play with your community. Sessions show up in Discord and players get a reminder 30 minutes before start.</p>
        </div>
        <div className="acts">
          <Button variant="primary" icon="plus" onClick={onSchedule ?? (() => update({ new: "1" }))}>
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
        <PastSessions sessions={list} />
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
      {selected && <SessionModal id={selected} onClose={closeSession} />}
    </>
  );
}
