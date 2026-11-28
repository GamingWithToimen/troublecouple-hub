import type { CSSProperties, HTMLAttributes, ReactNode } from "react";
import { cx } from "./cx";

export function Card({ className, children, ...rest }: HTMLAttributes<HTMLElement>) {
  return (
    <section className={cx("card", className)} {...rest}>
      {children}
    </section>
  );
}

export function CardHeader({ title, subtitle, action, style }: { title: ReactNode; subtitle?: ReactNode; action?: ReactNode; style?: CSSProperties }) {
  return (
    <div className="ch" style={style}>
      <h3>
        {title}
        {subtitle && <span className="sub">{subtitle}</span>}
      </h3>
      {action}
    </div>
  );
}
