import type { ReactNode } from "react";
import { Icon } from "./Icon";

export function Tag({ children, onRemove }: { children: ReactNode; onRemove?: () => void }) {
  return (
    <span className="tag">
      {children}
      {onRemove && (
        <button type="button" aria-label={`Remove ${typeof children === "string" ? children : "tag"}`} onClick={onRemove}>
          <Icon name="x" size="sm" />
        </button>
      )}
    </span>
  );
}
