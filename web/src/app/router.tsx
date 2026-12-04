import { lazy } from "react";
import { Route, Routes } from "react-router";
import { SignInPage } from "../features/auth/SignInPage";
import { OverviewPage } from "../features/overview/OverviewPage";
import { NotFoundPage } from "../features/placeholder/NotFoundPage";
import { AppShell } from "./AppShell";
import { AuthGuard } from "./AuthGuard";

// Phase 11: pages load when first opened. Sign-in and the Overview stay in the first bundle; the shell shows a
// skeleton while a page loads (AppShell).
const DiscordPage = lazy(() => import("../features/discord/DiscordPage").then((m) => ({ default: m.DiscordPage })));
const DesignSystemPage = lazy(() => import("../features/design-system/DesignSystemPage").then((m) => ({ default: m.DesignSystemPage })));
const SettingsPage = lazy(() => import("../features/settings/SettingsPage").then((m) => ({ default: m.SettingsPage })));
const StreamsPage = lazy(() => import("../features/streams/StreamsPage").then((m) => ({ default: m.StreamsPage })));
const ClipsPage = lazy(() => import("../features/clips/ClipsPage").then((m) => ({ default: m.ClipsPage })));
const AnalyticsPage = lazy(() => import("../features/analytics/AnalyticsPage").then((m) => ({ default: m.AnalyticsPage })));
const CommunityPage = lazy(() => import("../features/community/CommunityPage").then((m) => ({ default: m.CommunityPage })));
const SessionsPage = lazy(() => import("../features/sessions/SessionsPage").then((m) => ({ default: m.SessionsPage })));

// Every page exists as a placeholder in Phase 1; each phase replaces its placeholder with the real page.
export function AppRoutes() {
  return (
    <Routes>
      <Route path="/sign-in" element={<SignInPage />} />
      <Route element={<AuthGuard />}>
      <Route element={<AppShell />}>
        <Route index element={<OverviewPage />} />
        <Route path="streams" element={<StreamsPage />} />
        <Route path="clips" element={<ClipsPage />} />
        <Route path="community" element={<CommunityPage />} />
        <Route path="discord" element={<DiscordPage />} />
        <Route path="sessions" element={<SessionsPage />} />
        <Route path="analytics" element={<AnalyticsPage />} />
        <Route path="settings/:tab?" element={<SettingsPage />} />
        <Route path="design-system" element={<DesignSystemPage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Route>
      </Route>
    </Routes>
  );
}
