import type { ReactNode } from "react";
import { cx } from "./cx";
import { Icon, type IconName } from "./Icon";

interface EmptyStateProps {
  icon: IconName;
  title: string;
  children: ReactNode;
  action?: ReactNode;
  className?: string;
}

/** Says why the list is empty and offers one next action. */
export function EmptyState({ icon, title, children, action, className }: EmptyStateProps) {
  return (
    <div className={cx("empty", className)}>
      <span className="eic">
        <Icon name={icon} size="lg" />
      </span>
      <h4>{title}</h4>
      <p>{children}</p>
      {action}
    </div>
  );
}
