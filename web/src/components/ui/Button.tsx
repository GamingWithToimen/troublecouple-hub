import type { ButtonHTMLAttributes, ReactNode } from "react";
import { cx } from "./cx";
import { Icon, type IconName } from "./Icon";

const VARIANT_CLASS = {
  primary: "pri",
  secondary: "",
  ghost: "ghost",
  danger: "dng",
  confirm: "ok",
  twitch: "twitch",
  discord: "discord",
} as const;

type ButtonProps = Omit<ButtonHTMLAttributes<HTMLButtonElement>, "children"> & {
  variant?: keyof typeof VARIANT_CLASS;
  size?: "sm" | "md" | "lg";
  loading?: boolean;
  /** Icon size; defaults to sm for small buttons and md otherwise. */
  iconSize?: "sm" | "md";
} & (
    | { children: ReactNode; icon?: IconName; label?: never }
    /** Icon-only buttons need a label; it is also shown as the tooltip. */
    | { children?: never; icon: IconName; label: string }
  );

export function Button({ variant = "secondary", size = "md", loading = false, icon, iconSize, label, children, className, type = "button", disabled, onClick, ...rest }: ButtonProps) {
  const iconOnly = children === undefined;
  return (
    <button
      type={type}
      className={cx("btn", VARIANT_CLASS[variant], size !== "md" && size, iconOnly && "icon", loading && "loading", className)}
      disabled={disabled}
      // While loading the button keeps its look (the spinner replaces the text) but ignores clicks, like the prototype.
      aria-busy={loading || undefined}
      aria-disabled={loading || undefined}
      onClick={loading ? undefined : onClick}
      aria-label={iconOnly ? label : undefined}
      data-tip={iconOnly ? label : undefined}
      {...rest}
    >
      {icon && <Icon name={icon} size={iconSize ?? (size === "sm" && !iconOnly ? "sm" : "md")} />}
      {children}
    </button>
  );
}
