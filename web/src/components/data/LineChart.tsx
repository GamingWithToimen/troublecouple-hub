import { useEffect, useId, useRef, useState } from "react";
import { cx } from "../ui/cx";

export interface ChartSeries {
  name: string;
  data: number[];
  color: string;
  area?: boolean;
  dots?: boolean;
  bar?: boolean;
  dashed?: boolean;
  width?: number;
  endLabel?: string;
  format?: (v: number) => string;
}

interface LineChartProps {
  labels: string[];
  tips?: string[];
  series: ChartSeries[];
  ariaLabel: string;
  max?: number;
  yFormat?: (v: number) => string;
  yWidth?: number;
  right?: number;
  note?: { index: number; text: string };
  size?: "h200" | "h320";
}

const nice = (v: number) => {
  const p = 10 ** Math.floor(Math.log10(v || 1));
  return ([1, 2, 2.5, 3, 4, 5, 6, 8, 10].find((x) => v / p <= x) ?? 10) * p;
};
export const kf = (n: number) => (n >= 10000 ? `${Math.round(n / 1000)}K` : n >= 1000 ? `${(n / 1000).toFixed(1).replace(/\.0$/, "")}K` : String(Math.round(n)));
export const fmt = (n: number) => Math.round(n).toLocaleString("en-US");

/**
 * Port of the prototype's lineChart() (ADR-007): grid with nice ticks, smooth lines, areas, bars, dots, end labels,
 * a best-value note and a hover tooltip. Draws once its size is known (ResizeObserver), like the original.
 */
export function LineChart({ labels, tips, series, ariaLabel, max: fixedMax, yFormat, yWidth, right, note, size }: LineChartProps) {
  const id = useId().replace(/:/g, "");
  const svg = useRef<SVGSVGElement>(null);
  const [box, setBox] = useState({ w: 0, h: 0 });
  const [hover, setHover] = useState<number | null>(null);

  useEffect(() => {
    const el = svg.current;
    if (!el || typeof ResizeObserver === "undefined") return;
    const ro = new ResizeObserver(() => setBox({ w: el.clientWidth, h: el.clientHeight }));
    ro.observe(el);
    return () => ro.disconnect();
  }, []);

  const { w: W, h: H } = box;
  const sm = W < 520;
  const m = { l: yWidth ?? (sm ? 34 : 44), r: right ?? 12, t: 14, b: 28 };
  const n = labels.length;
  const all = series.flatMap((s) => s.data);
  const max = fixedMax ?? nice((Math.max(...all, 0) * 1.04) / 5) * 5;
  const min = 0;
  const X = (i: number) => m.l + (W - m.l - m.r) * (n === 1 ? 0.5 : i / (n - 1));
  const Y = (v: number) => H - m.b - ((H - m.t - m.b) * (v - min)) / (max - min || 1);
  const bw = Math.max(3, Math.min(26, ((W - m.l - m.r) / Math.max(n, 1)) * 0.62));
  const XB = (i: number) => m.l + ((W - m.l - m.r) * (i + 0.5)) / Math.max(n, 1);
  const hasBar = series.some((s) => s.bar);
  const XX = hasBar ? XB : X;
  const step = Math.max(1, Math.ceil(n / (sm ? 4 : W < 800 ? 6 : 9)));
  const yf = yFormat ?? kf;

  const onMove = (clientX: number) => {
    const b = svg.current?.getBoundingClientRect();
    if (!b || n === 0) return;
    const px = clientX - b.left;
    const i = hasBar ? Math.floor((px - m.l) / ((W - m.l - m.r) / n)) : Math.round((px - m.l) / ((W - m.l - m.r) / (n - 1 || 1)));
    setHover(Math.max(0, Math.min(n - 1, i)));
  };

  const ready = W > 0 && H > 0 && n > 0;
  const hx = hover === null ? 0 : XX(hover);
  return (
    <div className={cx("fig", size)} role="img" aria-label={ariaLabel}>
      <svg ref={svg}>
        {ready && (
          <>
            <defs>
              {series.map((s, j) => (
                <linearGradient key={s.name} id={`${id}g${j}`} x1="0" y1="0" x2="0" y2="1">
                  <stop offset="0" stopColor={s.color} stopOpacity=".38" />
                  <stop offset="1" stopColor={s.color} stopOpacity="0" />
                </linearGradient>
              ))}
            </defs>
            {[0, 1, 2, 3, 4, 5].map((t) => {
              const v = min + ((max - min) * t) / 5;
              const y = Y(v);
              return (
                <g key={t}>
                  <line className="gl" x1={m.l} x2={W - m.r} y1={y} y2={y} strokeDasharray={t ? "3 4" : undefined} />
                  <text className="tk" x={m.l - 8} y={y + 4} textAnchor="end">
                    {yf(v)}
                  </text>
                </g>
              );
            })}
            {labels.map((l, i) =>
              i % step === 0 || (i === n - 1 && (n - 1) % step > step / 2) ? (
                <text key={`${l}-${i}`} className="tk" x={XX(i)} y={H - 8} textAnchor="middle">
                  {l}
                </text>
              ) : null,
            )}
            {series.map((s, j) => {
              if (s.bar) {
                return s.data.map((v, i) => (
                  <rect key={`${s.name}-${i}`} x={XB(i) - bw / 2} y={Y(v)} width={bw} height={Math.max(0, Y(min) - Y(v))} rx={Math.min(4, bw / 3)} fill={s.color} />
                ));
              }
              const pts = s.data.map((v, i) => [XX(i), Y(v)] as const);
              let d = "";
              pts.forEach((p, i) => {
                const q = pts[i - 1];
                if (!q) {
                  d = `M${p[0]},${p[1]}`;
                  return;
                }
                const cx2 = (q[0] + p[0]) / 2;
                d += `C${cx2},${q[1]} ${cx2},${p[1]} ${p[0]},${p[1]}`;
              });
              const first = pts[0];
              const last = pts[pts.length - 1];
              return (
                <g key={s.name}>
                  {s.area && first && last && <path d={`${d}L${last[0]},${Y(min)}L${first[0]},${Y(min)}Z`} fill={`url(#${id}g${j})`} />}
                  <path d={d} fill="none" stroke={s.color} strokeWidth={s.width ?? 2.25} strokeDasharray={s.dashed ? "5 5" : undefined} strokeLinecap="round" />
                  {s.dots && pts.map((p, i) => <circle key={i} cx={p[0]} cy={p[1]} r={3} fill="var(--s1)" stroke={s.color} strokeWidth={2} />)}
                  {s.endLabel && !sm && last && (
                    <text x={last[0] - 6} y={last[1] - 10} textAnchor="end" fontSize={12} fontWeight={600} fill={s.color} style={{ paintOrder: "stroke", stroke: "var(--s1)", strokeWidth: 4 }}>
                      {s.endLabel}
                    </text>
                  )}
                </g>
              );
            })}
            {note && !sm && series[0]?.data[note.index] !== undefined && (
              <>
                <line x1={XX(note.index)} x2={XX(note.index)} y1={Y(series[0].data[note.index] ?? 0) - 6} y2={m.t + 6} stroke="var(--ink3)" strokeDasharray="2 3" />
                <text x={XX(note.index) + (XX(note.index) > W / 2 ? -8 : 8)} y={m.t + 10} textAnchor={XX(note.index) > W / 2 ? "end" : "start"} fontSize={12} fill="var(--ink)" style={{ paintOrder: "stroke", stroke: "var(--s1)", strokeWidth: 4 }}>
                  {note.text}
                </text>
              </>
            )}
            {hover !== null && (
              <>
                <line className="gl" x1={hx} x2={hx} y1={m.t} y2={H - m.b} stroke="var(--line2)" />
                {series
                  .filter((s) => !s.bar)
                  .map((s) => (
                    <circle key={s.name} cx={hx} cy={Y(s.data[hover] ?? 0)} r={4.5} fill={s.color} stroke="var(--s1)" strokeWidth={2} />
                  ))}
              </>
            )}
            <rect
              x={m.l}
              y={0}
              width={Math.max(0, W - m.l - m.r)}
              height={H}
              fill="transparent"
              onMouseMove={(e) => onMove(e.clientX)}
              onTouchStart={(e) => e.touches[0] && onMove(e.touches[0].clientX)}
              onMouseLeave={() => setHover(null)}
            />
          </>
        )}
      </svg>
      {hover !== null && ready && (
        <div className="tip" style={{ display: "block", top: 8, left: Math.min(W - 180, Math.max(0, hx + (hx > W / 2 ? -194 : 14))) }}>
          <b>{tips?.[hover] ?? labels[hover]}</b>
          {series.map((s) => (
            <div className="tr" key={s.name}>
              <span>
                <i style={{ background: s.color }} />
                {s.name}
              </span>
              <b className="num" style={{ margin: 0 }}>
                {(s.format ?? yFormat ?? fmt)(s.data[hover] ?? 0)}
              </b>
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
