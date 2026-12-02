import { useEffect } from "react";
import { useNavigate } from "react-router";

const typing = (e: KeyboardEvent) => {
  const t = e.target as HTMLElement | null;
  return t !== null && (/^(INPUT|TEXTAREA|SELECT)$/.test(t.tagName) || t.isContentEditable);
};

/** "/" search, "S" schedule a stream, "G" plan a gaming session (design-analysis.md §2). */
export function useShortcuts() {
  const navigate = useNavigate();
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.defaultPrevented || e.repeat || e.ctrlKey || e.altKey || e.metaKey || typing(e) || document.querySelector('[aria-modal="true"]')) return;
      const key = e.key.toLowerCase();
      if (key === "/") {
        e.preventDefault();
        document.querySelector<HTMLInputElement>("[data-global-search]")?.focus();
      } else if (key === "s") {
        e.preventDefault();
        void navigate("/streams?new=1");
      } else if (key === "g") {
        e.preventDefault();
        void navigate("/sessions?new=1");
      }
    };
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, [navigate]);
}
