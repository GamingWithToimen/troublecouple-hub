import { createContext, useCallback, useContext, useRef, useState, type ReactNode } from "react";
import { Icon, type IconName } from "./Icon";

export interface ToastOptions {
  kind: "ok" | "err" | "info";
  title: string;
  body?: string;
  undo?: () => void;
}

interface ToastItem extends ToastOptions {
  id: number;
}

const ICONS: Record<ToastOptions["kind"], IconName> = { ok: "check", err: "alert", info: "sparkle" };
const ToastContext = createContext<(t: ToastOptions) => void>(() => {});

/** Toasts auto-dismiss after 4.2 s, or 7 s when they offer Undo (design-analysis.md §6). */
export function ToastProvider({ children }: { children: ReactNode }) {
  const [items, setItems] = useState<ToastItem[]>([]);
  const next = useRef(0);

  const dismiss = useCallback((id: number) => setItems((all) => all.filter((t) => t.id !== id)), []);

  const show = useCallback(
    (t: ToastOptions) => {
      const id = ++next.current;
      setItems((all) => [...all, { ...t, id }]);
      setTimeout(() => dismiss(id), t.undo ? 7000 : 4200);
    },
    [dismiss],
  );

  return (
    <ToastContext.Provider value={show}>
      {children}
      <div className="toasts" aria-live="polite">
        {items.map((t) => (
          <div key={t.id} className={`toast ${t.kind}`}>
            <span className="nico">
              <Icon name={ICONS[t.kind]} size="sm" />
            </span>
            <div className="tx">
              <b>{t.title}</b>
              {t.body && <span>{t.body}</span>}
            </div>
            {t.undo && (
              <button
                type="button"
                className="btn sm ghost"
                onClick={() => {
                  t.undo?.();
                  dismiss(t.id);
                }}
              >
                Undo
              </button>
            )}
          </div>
        ))}
      </div>
    </ToastContext.Provider>
  );
}

export const useToast = () => useContext(ToastContext);
