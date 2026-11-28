import type { CSSProperties } from "react";
import { cx } from "../ui/cx";
import { Icon, type IconName } from "../ui/Icon";
import { Sparkline } from "./Sparkline";

interface KpiTileProps {
  icon: IconName;
  label: string;
  value: string;
  current: number;
  previous?: number;
  previousLabel?: string;
  spark?: number[];
  className?: string;
  style?: CSSProperties;
}

/** Value, ▲/▼ delta against the previous period (no delta when there is none) and an optional sparkline. */
export function KpiTile({ icon, label, value, current, previous, previousLabel, spark, className, style }: KpiTileProps) {
  const delta = previous ? Math.round(((current - previous) / previous) * 100) : null;
  return (
    <div className={cx("card kpi", className)} style={style}>
      <span className="lb">
        <Icon name={icon} size="sm" />
        {label}
      </span>
      <span className="v">{value}</span>
      {delta !== null && (
        <span className={cx("dl", delta >= 0 ? "up" : "dn")}>
          {delta >= 0 ? "▲" : "▼"} {Math.abs(delta)}%<span>vs {previousLabel ?? previous}</span>
        </span>
      )}
      {spark && (
        <div className="spark">
          <Sparkline data={spark} />
        </div>
      )}
    </div>
  );
}
