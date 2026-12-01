import { Link } from "react-router";
import { Button } from "../../components/ui/Button";
import { CardHeader } from "../../components/ui/Card";
import { Skeleton } from "../../components/ui/Skeleton";
import { categoryName, type CalendarSession, type Stream } from "./api";
import { DAY_LONG, MONTH_LONG, ft, isoD, monthGrid } from "./format";

interface CalendarProps {
  year: number;
  month: number;
  today: string;
  streams: Stream[] | undefined;
  sessions?: CalendarSession[];
  selectedId: string | undefined;
  onSelect: (stream: Stream) => void;
  onPlanDay: (day: string) => void;
  onNavigate: (delta: -1 | 0 | 1) => void;
}

/** The prototype's month calendar: Monday first, chips per stream, click an empty future day to plan one. */
export function Calendar({ year, month, today, streams, sessions = [], selectedId, onSelect, onPlanDay, onNavigate }: CalendarProps) {
  const days = monthGrid(year, month);
  const byDay = new Map<string, Stream[]>();
  for (const s of streams ?? []) {
    const day = isoD(new Date(s.startsAt));
    byDay.set(day, [...(byDay.get(day) ?? []), s]);
  }
  const sessionsByDay = new Map<string, CalendarSession[]>();
  for (const s of sessions) {
    const day = isoD(new Date(s.startsAt));
    sessionsByDay.set(day, [...(sessionsByDay.get(day) ?? []), s]);
  }

  return (
    <>
      <CardHeader
        title={`${MONTH_LONG[month]} ${year}`}
        action={
          <>
            <div className="legend hide-m">
              <span>
                <i style={{ background: "var(--acc)" }} />
                Scheduled
              </span>
              <span>
                <i style={{ background: "var(--warn)" }} />
                Draft
              </span>
              <span>
                <i style={{ background: "#4b4b5e" }} />
                Ended
              </span>
              <span>
                <i style={{ background: "var(--cyan)" }} />
                Gaming session
              </span>
            </div>
            <div className="row" style={{ gap: 6 }}>
              <Button size="sm" onClick={() => onNavigate(0)}>
                Today
              </Button>
              <Button size="sm" icon="left" label="Previous month" onClick={() => onNavigate(-1)} />
              <Button size="sm" icon="right" label="Next month" onClick={() => onNavigate(1)} />
            </div>
          </>
        }
      />
      <div className="cal">
        {["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"].map((d) => (
          <div className="dh" key={d}>
            {d}
          </div>
        ))}
        {days.map((day) => {
          const date = new Date(`${day}T12:00:00Z`);
          const inMonth = date.getUTCMonth() === month;
          const label = `${DAY_LONG[date.getUTCDay()]} ${date.getUTCDate()} ${MONTH_LONG[date.getUTCMonth()]}: plan a stream`;
          const plan = () => onPlanDay(day);
          return (
            <div
              key={day}
              className={["dc", inMonth ? "" : "out", day === today ? "today" : ""].filter(Boolean).join(" ")}
              role="button"
              tabIndex={0}
              aria-label={label}
              onClick={(e) => {
                if (e.target === e.currentTarget) plan();
              }}
              onKeyDown={(e) => {
                if ((e.key === "Enter" || e.key === " ") && e.target === e.currentTarget) {
                  e.preventDefault();
                  plan();
                }
              }}
            >
              <span className="dn">{date.getUTCDate()}</span>
              {streams === undefined && inMonth && day === today && <Skeleton style={{ height: 18 }} />}
              {(byDay.get(day) ?? []).map((s) => (
                <button key={s.id} type="button" className={`ev ${s.status}${s.id === selectedId ? " sel" : ""}`} title={s.title} onClick={() => onSelect(s)}>
                  <b>{ft(new Date(s.startsAt))}</b>
                  {categoryName(s)}
                </button>
              ))}
              {(sessionsByDay.get(day) ?? []).map((s) => (
                <Link key={s.id} className="ev sess" to={`/sessions?session=${s.id}`} title={s.title}>
                  <b>{ft(new Date(s.startsAt))}</b>
                  {s.game}
                </Link>
              ))}
            </div>
          );
        })}
      </div>
      <p className="dim" style={{ fontSize: 13, marginTop: 10 }}>
        Click an empty day to plan a stream on it. On phones, tap a day to see its streams in the panel below. Times are shown in Amsterdam time (CET).
      </p>
    </>
  );
}
