import type { ReactNode } from "react";
import { cx } from "./cx";
import { Icon } from "./Icon";

interface AlertProps {
  tone: "error" | "warning" | "info";
  title: ReactNode;
  children?: ReactNode;
  action?: ReactNode;
}

/** Red for errors (alert), amber for integration problems and blue/accent for hints (status). */
export function Alert({ tone, title, children, action }: AlertProps) {
  return (
    <div className={cx("errbox", tone === "warning" && "warn", tone === "info" && "info")} role={tone === "error" ? "alert" : "status"}>
      <Icon name={tone === "warning" ? "warn" : "alert"} />
      <div style={action ? { flex: 1 } : undefined}>
        <b>{title}</b>
        {children && <span>{children}</span>}
      </div>
      {action}
    </div>
  );
}
