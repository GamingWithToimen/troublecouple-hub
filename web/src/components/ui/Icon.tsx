import { cx } from "./cx";
import type { IconName } from "./iconNames";

export type { IconName };

interface IconProps {
  name: IconName;
  size?: "sm" | "md" | "lg";
  className?: string;
}

/** Icon from the prototype sprite (index.html). Decorative: label the control that contains it. */
export function Icon({ name, size = "md", className }: IconProps) {
  return (
    <svg className={cx("i", size !== "md" && size, className)} aria-hidden="true">
      <use href={`#i-${name}`} />
    </svg>
  );
}
