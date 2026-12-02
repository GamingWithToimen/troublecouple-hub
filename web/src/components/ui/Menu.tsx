import { createContext, useContext, useEffect, useRef, useState, type ReactNode } from "react";
import { cx } from "./cx";
import { Icon, type IconName } from "./Icon";

const CloseMenu = createContext<() => void>(() => {});

/** For menu content that is not a MenuItem (the notification list). */
export const useCloseMenu = () => useContext(CloseMenu);

interface MenuProps {
  trigger: ReactNode;
  children: ReactNode;
  align?: "right" | "left";
  /** Classes for the trigger button; defaults to a secondary button with a chevron. */
  triggerClassName?: string;
  triggerLabel?: string;
  menuClassName?: string;
  menuStyle?: React.CSSProperties;
  wrapperClassName?: string;
  wrapperStyle?: React.CSSProperties;
}

/** Opens below its trigger; closes on outside click, Escape or choosing an item (design-analysis.md §6). */
export function Menu({ trigger, children, align = "right", triggerClassName, triggerLabel, menuClassName, menuStyle, wrapperClassName, wrapperStyle }: MenuProps) {
  const [open, setOpen] = useState(false);
  const wrap = useRef<HTMLDivElement>(null);
  const button = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    if (!open) return;
    const onDown = (e: MouseEvent) => {
      if (!wrap.current?.contains(e.target as Node)) setOpen(false);
    };
    const onKey = (e: KeyboardEvent) => {
      if (e.key === "Escape") {
        setOpen(false);
        button.current?.focus();
      }
    };
    document.addEventListener("mousedown", onDown);
    document.addEventListener("keydown", onKey);
    return () => {
      document.removeEventListener("mousedown", onDown);
      document.removeEventListener("keydown", onKey);
    };
  }, [open]);

  return (
    <div className={cx("mw", wrapperClassName)} style={wrapperStyle} ref={wrap}>
      <button
        ref={button}
        type="button"
        className={triggerClassName ?? "btn"}
        aria-haspopup="menu"
        aria-expanded={open}
        aria-label={triggerLabel}
        onClick={() => setOpen((o) => !o)}
      >
        {trigger}
        {triggerClassName === undefined && <Icon name="down" size="sm" />}
      </button>
      {open && (
        <CloseMenu.Provider value={() => setOpen(false)}>
          <div className={cx("menu open", align === "left" && "left", menuClassName)} role="menu" style={menuStyle}>
            {children}
          </div>
        </CloseMenu.Provider>
      )}
    </div>
  );
}

interface MenuItemProps {
  children: ReactNode;
  icon?: IconName;
  shortcut?: string;
  danger?: boolean;
  /** Not in the prototype: marked so the visual comparison can hide it. */
  added?: boolean;
  onSelect?: () => void;
}

export function MenuItem({ children, icon, shortcut, danger, added, onSelect }: MenuItemProps) {
  const close = useContext(CloseMenu);
  return (
    <button
      type="button"
      role="menuitem"
      className={cx("mi", danger && "dng")}
      data-added={added ? "" : undefined}
      onClick={() => {
        close();
        onSelect?.();
      }}
    >
      {icon && <Icon name={icon} />}
      {children}
      {shortcut && <small>{shortcut}</small>}
    </button>
  );
}

export const MenuHeading = ({ children }: { children: ReactNode }) => <div className="mh">{children}</div>;
export const MenuSeparator = () => <div className="msep" role="separator" />;
