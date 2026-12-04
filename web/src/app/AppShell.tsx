import { Suspense, useEffect, useState } from "react";
import { Outlet, useLocation } from "react-router";
import { MobileTabBar } from "../components/layout/MobileTabBar";
import { Sidebar } from "../components/layout/Sidebar";
import { TopBar } from "../components/layout/TopBar";
import { cx } from "../components/ui/cx";
import { Skeleton } from "../components/ui/Skeleton";
import { AnnouncementHost } from "../features/discord/AnnouncementModal";
import { usePreferences } from "../hooks/usePreferences";
import { titleFor } from "./navigation";
import { useShortcuts } from "./useShortcuts";

/**
 * The app frame. `.app` is the container that every responsive rule queries (ADR-006), so the layout
 * reacts to the frame's width: full sidebar, icon rail (≤ 1100 px) or drawer + tab bar (≤ 680 px).
 */
export function AppShell() {
  const { preferences, update } = usePreferences();
  const location = useLocation();
  useShortcuts();
  const title = titleFor(location.pathname);
  // The phone drawer belongs to the page it was opened on, so navigating closes it without an extra render.
  const [navOpenOn, setNavOpenOn] = useState<string | null>(null);
  const navOpen = navOpenOn === location.pathname;
  const setNavOpen = (open: boolean) => setNavOpenOn(open ? location.pathname : null);

  useEffect(() => {
    document.title = title === "Overview" ? "TroubleCouple Hub" : `${title} · TroubleCouple Hub`;
  }, [title]);

  return (
    <div className={cx("app", preferences.sidebarCollapsed && "collapsed", navOpen && "navopen")}>
      <div className="shell">
        <Sidebar collapsed={preferences.sidebarCollapsed} onToggleCollapsed={() => update({ sidebarCollapsed: !preferences.sidebarCollapsed })} />
        <div className="scrim" data-testid="scrim" onClick={() => setNavOpen(false)} />
        <div className="main">
          <TopBar title={title} onOpenNav={() => setNavOpen(true)} />
          <div className="view">
            <Suspense fallback={<PageLoading />}>
              <Outlet />
            </Suspense>
          </div>
        </div>
        <MobileTabBar onOpenNav={() => setNavOpen(true)} />
        <AnnouncementHost />
      </div>
    </div>
  );
}

/** While a page's code loads (lazy routes, Phase 11). */
function PageLoading() {
  return (
    <div role="status" aria-label="Loading page" style={{ display: "flex", flexDirection: "column", gap: 16 }}>
      <Skeleton style={{ height: 32, width: "40%" }} />
      <Skeleton style={{ height: 240 }} />
    </div>
  );
}
