import { createContext, useCallback, useContext, useLayoutEffect, useMemo, useState, type ReactNode } from "react";

export const ACCENTS = ["purple", "blue", "cyan", "magenta"] as const;
export const THEMES = ["midnight", "oled"] as const;
export const DENSITIES = ["comfortable", "compact"] as const;

export type Accent = (typeof ACCENTS)[number];
export type Theme = (typeof THEMES)[number];
export type Density = (typeof DENSITIES)[number];

export interface Preferences {
  accent: Accent;
  theme: Theme;
  density: Density;
  sidebarCollapsed: boolean;
}

export const DEFAULT_PREFERENCES: Preferences = { accent: "purple", theme: "midnight", density: "comfortable", sidebarCollapsed: false };

// Stored in the browser for now; Phase 2 persists them per user (GET/PUT /api/me/preferences).
const STORAGE_KEY = "tc-hub-preferences";

const pick = <T extends string>(allowed: readonly T[], value: unknown, fallback: T): T =>
  allowed.includes(value as T) ? (value as T) : fallback;

function load(): Preferences {
  try {
    const raw = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? "{}") as Record<string, unknown>;
    return {
      accent: pick(ACCENTS, raw.accent, DEFAULT_PREFERENCES.accent),
      theme: pick(THEMES, raw.theme, DEFAULT_PREFERENCES.theme),
      density: pick(DENSITIES, raw.density, DEFAULT_PREFERENCES.density),
      sidebarCollapsed: raw.sidebarCollapsed === true,
    };
  } catch {
    return DEFAULT_PREFERENCES;
  }
}

/** Mirrors the prototype's applyPrefs(): defaults remove the attribute so the base tokens apply. */
function apply(p: Preferences) {
  const root = document.documentElement;
  if (p.accent === "purple") delete root.dataset.accent;
  else root.dataset.accent = p.accent;
  if (p.theme === "midnight") delete root.dataset.bg;
  else root.dataset.bg = p.theme;
  if (p.density === "compact") root.dataset.density = "compact";
  else delete root.dataset.density;
}

interface PreferencesContextValue {
  preferences: Preferences;
  update(changes: Partial<Preferences>): void;
}

const PreferencesContext = createContext<PreferencesContextValue | null>(null);

export function PreferencesProvider({ children }: { children: ReactNode }) {
  const [preferences, setPreferences] = useState<Preferences>(load);

  useLayoutEffect(() => apply(preferences), [preferences]);

  const update = useCallback((changes: Partial<Preferences>) => {
    setPreferences((current) => {
      const next = { ...current, ...changes };
      try {
        localStorage.setItem(STORAGE_KEY, JSON.stringify(next));
      } catch {
        // Storage can be blocked (private mode); the change still applies for this visit.
      }
      return next;
    });
  }, []);

  const value = useMemo(() => ({ preferences, update }), [preferences, update]);
  return <PreferencesContext.Provider value={value}>{children}</PreferencesContext.Provider>;
}

export function usePreferences(): PreferencesContextValue {
  const value = useContext(PreferencesContext);
  if (!value) throw new Error("usePreferences must be used inside <PreferencesProvider>");
  return value;
}
