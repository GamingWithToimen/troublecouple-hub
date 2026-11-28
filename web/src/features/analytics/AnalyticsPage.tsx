import { useSearchParams } from "react-router";
import { fmt, LineChart } from "../../components/data/LineChart";
import { KpiTile } from "../../components/data/KpiTile";
import { Button } from "../../components/ui/Button";
import { Card, CardHeader } from "../../components/ui/Card";
import { EmptyState } from "../../components/ui/EmptyState";
import { Skeleton } from "../../components/ui/Skeleton";
import { useToast } from "../../components/ui/Toast";
import { apiGetText } from "../../lib/api/client";
import { durf, fd } from "../streams/format";
import { TwitchBanner } from "../streams/TwitchBanner";
import { RANGES, useBestStreams, useCategories, useGrowth, useHeatmap, useRetention, useStreamPoints, useSummary, type HeatCell, type Range } from "./api";

const MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
const MONTHS_LONG = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
const pct = (a: number, b: number) => (b ? Math.round(((a - b) / b) * 100) : 0);
const minuteLabel = (m: number) => (!m ? "Start" : m % 60 ? (m > 60 ? `${Math.floor(m / 60)}h${m % 60}` : `${m}m`) : `${m / 60}h`);
const NO_HISTORY = "Twitch keeps no viewer history, so this starts with your first stream measured by the hub (or a Creator Dashboard import).";

/** Analytics (prototype P.analytics) on the hub's own measurements; decision D9 replaces what Twitch cannot provide. */
export function AnalyticsPage() {
  const [params, setParams] = useSearchParams();
  const range = (RANGES.find(([r]) => r === params.get("range"))?.[0] ?? "30d") as Range;
  const label = RANGES.find(([r]) => r === range)?.[1] ?? "30 days";
  const toast = useToast();
  const summary = useSummary(range);
  const points = useStreamPoints(range);

  const copyCsv = async () => {
    try {
      await navigator.clipboard.writeText(await apiGetText(`/api/analytics/export?range=${range}`));
      toast({ kind: "ok", title: "CSV copied", body: `Every stream of the last ${label}, ready to paste.` });
    } catch (e) {
      toast({ kind: "err", title: "Could not copy the CSV", body: e instanceof Error ? e.message : "" });
    }
  };

  const s = summary.data;
  const cur = s?.current;
  const prev = s?.previous;
  const d0 = cur && prev ? pct(cur.avgViewers, prev.avgViewers) : 0;
  const data = points.data ?? [];
  const best = data.length ? data.reduce((b, p, i) => (p.avg > (data[b]?.avg ?? 0) ? i : b), 0) : -1;

  return (
    <>
      <TwitchBanner />
      <div className="ph">
        <div className="tx">
          <p>
            Your streams as the hub measured them · last {label} compared with the {label} before
          </p>
        </div>
        <div className="acts">
          <div className="seg" role="group" aria-label="Date range">
            {RANGES.map(([r, l]) => (
              <button key={r} type="button" className={range === r ? "on" : undefined} aria-pressed={range === r} onClick={() => setParams({ range: r }, { replace: true })}>
                {l}
              </button>
            ))}
          </div>
          <Button icon="copy" onClick={() => void copyCsv()}>
            Copy CSV
          </Button>
        </div>
      </div>

      <div className="g kpis" style={{ gridTemplateColumns: "repeat(auto-fit,minmax(170px,1fr))" }}>
        {cur && prev ? (
          <>
            <KpiTile icon="eye" label="Average viewers" value={fmt(cur.avgViewers)} current={cur.avgViewers} previous={prev.avgViewers} previousLabel={fmt(prev.avgViewers)} spark={spark(s.sparklines.avgViewers)} />
            <KpiTile icon="trend" label="Peak viewers" value={fmt(cur.peakViewers)} current={cur.peakViewers} previous={prev.peakViewers} previousLabel={fmt(prev.peakViewers)} spark={spark(s.sparklines.peakViewers)} />
            <KpiTile icon="heart" label="Followers gained" value={`+${fmt(cur.followersGained)}`} current={cur.followersGained} previous={prev.followersGained} previousLabel={`+${fmt(prev.followersGained)}`} spark={spark(s.sparklines.followersGained)} />
            <KpiTile icon="clock" label="Hours streamed" value={`${cur.hoursStreamed.toFixed(1)}h`} current={cur.hoursStreamed} previous={prev.hoursStreamed} previousLabel={`${prev.hoursStreamed.toFixed(1)}h`} spark={spark(s.sparklines.minutesStreamed)} />
          </>
        ) : (
          [0, 1, 2, 3].map((i) => <Skeleton key={i} style={{ height: 128 }} />)
        )}
      </div>

      <Card>
        <CardHeader
          title={data.length ? `Average viewers ${d0 >= 0 ? "up" : "down"} ${Math.abs(d0)}% over the last ${label}` : "Average and peak viewers"}
          subtitle={`${range === "12m" ? "Monthly average and highest peak" : "Every stream in the period"} · hover for details`}
          action={<Legend items={[["Average viewers", "var(--acc)", false], ["Peak viewers", "var(--cyan)", true]]} />}
        />
        {data.length ? (
          <LineChart
            size="h320"
            ariaLabel="Line chart of average and peak viewers per stream for the selected range"
            labels={data.map((p) => p.label)}
            tips={data.map((p) => p.tooltip)}
            series={[
              { name: "Average viewers", data: data.map((p) => p.avg), color: "var(--acc)", area: true, dots: data.length < 20 },
              { name: "Peak viewers", data: data.map((p) => p.peak), color: "var(--cyan)", width: 1.75, dashed: true },
            ]}
            note={best >= 0 ? { index: best, text: `Best: ${fmt(data[best]?.avg ?? 0)} avg` } : undefined}
          />
        ) : (
          <EmptyState icon="chart" title="No streams with viewer data in this period">
            {NO_HISTORY}
          </EmptyState>
        )}
      </Card>

      <div className="g c2">
        <AudienceCard />
        <Card>
          <CardHeader title="Followers gained" subtitle={`${range === "12m" ? "Per month" : "Per stream"} · total +${fmt(cur?.followersGained ?? 0)}`} />
          {data.length ? (
            <LineChart
              ariaLabel="Bar chart of followers gained"
              labels={data.map((p) => p.label)}
              tips={data.map((p) => p.tooltip)}
              series={[{ name: "Followers", data: data.map((p) => p.followers), color: "var(--acc2)", bar: true, format: (v) => `+${v}` }]}
            />
          ) : (
            <EmptyState icon="heart" title="No followers counted yet">
              Follows during a stream are counted live from now on.
            </EmptyState>
          )}
        </Card>
      </div>

      <div className="g c2">
        <CategoriesCard range={range} />
        <GrowthCard />
      </div>

      <div className="g c84" style={{ alignItems: "start" }}>
        <BestCard range={range} label={label} />
        <HeatmapCard range={range} />
      </div>
    </>
  );
}

const spark = (data: number[]) => (data.length > 1 ? data : undefined);

function Legend({ items }: { items: [string, string, boolean][] }) {
  return (
    <div className="legend">
      {items.map(([name, color, line]) => (
        <span key={name}>
          <i className={line ? "ln" : undefined} style={{ background: color }} />
          {name}
        </span>
      ))}
    </div>
  );
}

/** D9: replaces Twitch's retention, which the API does not offer. */
function AudienceCard() {
  const r = useRetention().data;
  const at120 = r?.last[8];
  return (
    <Card>
      <CardHeader
        title={at120 !== undefined ? `${Math.round(at120)}% of the peak audience is still there after two hours` : "Audience over the stream"}
        subtitle="Viewers as % of the peak, last stream vs your 30-day average"
      />
      {r && r.last.length > 1 ? (
        <>
          <div style={{ marginBottom: 8 }}>
            <Legend
              items={[
                [r.streamTitle ?? "Last stream", "var(--acc2)", true],
                ["30-day average", "var(--ink3)", true],
              ]}
            />
          </div>
          <LineChart
            ariaLabel="Audience over the stream: last stream against the 30-day average"
            labels={r.minutes.map(minuteLabel)}
            tips={r.minutes.map((m) => (m ? `${m} minutes in` : "Stream start"))}
            max={100}
            yFormat={(v) => `${Math.round(v)}%`}
            yWidth={44}
            series={[
              { name: "Last stream", data: r.last, color: "var(--acc2)", area: true },
              { name: "30-day average", data: r.average, color: "var(--ink3)", width: 1.75, dashed: true },
            ]}
          />
        </>
      ) : (
        <EmptyState icon="users" title="No minute-by-minute data yet">
          The hub records viewers every minute while you are live. This chart appears after your first measured stream.
        </EmptyState>
      )}
    </Card>
  );
}

function CategoriesCard({ range }: { range: Range }) {
  const cats = useCategories(range).data ?? [];
  const maxHours = Math.max(...cats.map((c) => c.hours), 1);
  const top = [...cats].sort((a, b) => b.avgViewers - a.avgViewers)[0];
  return (
    <Card>
      <CardHeader title={top && top.avgViewers > 0 ? `${top.game} draws the biggest crowd` : "Categories"} subtitle="Hours streamed and average viewers per category" />
      {cats.length ? (
        <div className="hb">
          <span className="dim" style={{ fontSize: 12 }}>
            Category
          </span>
          <span className="dim" style={{ fontSize: 12 }}>
            Hours streamed
          </span>
          <span className="dim" style={{ fontSize: 12, textAlign: "right" }}>
            Avg viewers
          </span>
          {cats.map((c) => (
            <CategoryRowView key={c.game} game={c.game} hours={c.hours} avg={c.avgViewers} width={(c.hours / maxHours) * 100} />
          ))}
        </div>
      ) : (
        <EmptyState icon="pad" title="No streams in this period">
          Pick a longer range to compare categories.
        </EmptyState>
      )}
    </Card>
  );
}

function CategoryRowView({ game, hours, avg, width }: { game: string; hours: number; avg: number; width: number }) {
  return (
    <>
      <span className="nm">{game}</span>
      <span className="bar">
        <i style={{ width: `${width}%` }} />
      </span>
      <span className="num" style={{ textAlign: "right" }}>
        <b>{fmt(avg)}</b> <span className="dim">· {hours.toFixed(0)}h</span>
      </span>
    </>
  );
}

function GrowthCard() {
  const growth = useGrowth().data ?? [];
  const last = growth.at(-1);
  return (
    <Card>
      <CardHeader title="Community growth" subtitle="Twitch followers, last 12 months · Discord follows in Phase 7" action={<Legend items={[["Followers", "var(--acc)", true]]} />} />
      {growth.length > 1 ? (
        <LineChart
          ariaLabel={`Twitch followers per month, now ${fmt(last?.followers ?? 0)}`}
          labels={growth.map((g) => MONTHS[Number(g.month.slice(5)) - 1] ?? g.month)}
          tips={growth.map((g) => `${MONTHS_LONG[Number(g.month.slice(5)) - 1] ?? ""} ${g.month.slice(0, 4)}`)}
          right={16}
          series={[{ name: "Twitch followers", data: growth.map((g) => g.followers), color: "var(--acc)", area: true, endLabel: fmt(last?.followers ?? 0) }]}
        />
      ) : (
        <EmptyState icon="trend" title="Growth starts with the daily snapshots">
          {last ? `${fmt(last.followers)} followers today. ` : ""}The hub saves your follower count every night; the line appears after the second month.
        </EmptyState>
      )}
    </Card>
  );
}

function BestCard({ range, label }: { range: Range; label: string }) {
  const best = useBestStreams(range).data ?? [];
  return (
    <Card>
      <CardHeader title="Best performing streams" subtitle={`Top 5 by average viewers in the last ${label}`} />
      {best.length ? (
        <div className="tw">
          <table className="stack">
            <thead>
              <tr>
                <th>Stream</th>
                <th className="hide-m">Date</th>
                <th className="r">Avg</th>
                <th className="r">Peak</th>
                <th className="r hide-m">Length</th>
                <th className="r">Followers</th>
              </tr>
            </thead>
            <tbody>
              {best.map((b, i) => (
                <tr key={b.streamId}>
                  <td>
                    <div className="who">
                      <b style={{ fontFamily: "var(--fd)", color: i ? "var(--ink3)" : "var(--acc2)", width: 18 }}>{i + 1}</b>
                      <div>
                        <b style={{ display: "block", whiteSpace: "normal" }}>{b.title}</b>
                        <span className="dim" style={{ fontSize: 13 }}>
                          {b.category}
                        </span>
                      </div>
                    </div>
                  </td>
                  <td className="hide-m nw">{fd(new Date(b.startsAt))}</td>
                  <td className="r num">
                    <b>{fmt(b.avg)}</b>
                  </td>
                  <td className="r num">{fmt(b.peak)}</td>
                  <td className="r hide-m nw">{durf(b.durationMin)}</td>
                  <td className="r num">+{b.followers}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : (
        <EmptyState icon="chart" title="No streams in this period">
          Pick a longer range to see your best streams.
        </EmptyState>
      )}
    </Card>
  );
}

/** D9: average viewers by start day and hour of your own streams (Twitch has no "when followers are online"). */
function HeatmapCard({ range }: { range: Range }) {
  const cells = useHeatmap(range).data ?? [];
  const hours = [16, 17, 18, 19, 20, 21, 22, 23];
  const days = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];
  const peak = cells.reduce<HeatCell | undefined>((b, c) => ((c.value ?? 0) > (b?.value ?? 0) ? c : b), undefined);
  const cell = (d: string, h: number) => cells.find((c) => c.day === d && c.hour === h);
  return (
    <Card>
      <CardHeader
        title={peak?.value ? `Your best start time: ${peak.day} ${peak.hour}:00` : "When your streams draw the most viewers"}
        subtitle="Average viewers by start day and hour (Amsterdam)"
      />
      <div className="heat">
        <span />
        {hours.map((h) => (
          <span className="hx" key={h}>
            {h}
          </span>
        ))}
        {days.map((d) => (
          <Row key={d} day={d}>
            {hours.map((h) => {
              const c = cell(d, h);
              const v = c?.value ?? 0;
              return (
                <i
                  key={h}
                  style={{ background: c?.value === null || !c ? "var(--s2)" : `color-mix(in srgb,var(--acc) ${Math.round(v * 100)}%,var(--s2))` }}
                  title={c?.avgViewers ? `${d} ${h}:00 · ${fmt(c.avgViewers)} average viewers` : `${d} ${h}:00 · no streams`}
                />
              );
            })}
          </Row>
        ))}
      </div>
      <div className="row" style={{ marginTop: 12, fontSize: 12, color: "var(--ink3)", gap: 8 }}>
        Fewer
        <span style={{ display: "flex", gap: 3 }}>
          {[15, 35, 55, 75, 95].map((p) => (
            <i key={p} style={{ width: 18, height: 10, borderRadius: 3, background: `color-mix(in srgb,var(--acc) ${p}%,var(--s2))` }} />
          ))}
        </span>
        More viewers
      </div>
    </Card>
  );
}

function Row({ day, children }: { day: string; children: React.ReactNode }) {
  return (
    <>
      <span>{day}</span>
      {children}
    </>
  );
}
