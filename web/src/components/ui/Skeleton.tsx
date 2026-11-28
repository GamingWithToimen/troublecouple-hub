import type { CSSProperties } from "react";

export const Skeleton = ({ style }: { style?: CSSProperties }) => <div className="sk" style={style} aria-hidden="true" />;

export function Spinner({ label, size = 40 }: { label: string; size?: number }) {
  return (
    <div className="row">
      <div className="spin" role="status" aria-label={label} style={size === 40 ? undefined : { width: size, height: size, borderWidth: 2 }} />
      <span className="mut">{label}</span>
    </div>
  );
}
