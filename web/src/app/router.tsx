import { Route, Routes } from "react-router";
import { SignInPage } from "../features/auth/SignInPage";
import { DesignSystemPage } from "../features/design-system/DesignSystemPage";
import { OverviewPage } from "../features/overview/OverviewPage";
import { NotFoundPage } from "../features/placeholder/NotFoundPage";
import { PlaceholderPage } from "../features/placeholder/PlaceholderPage";
import { AppShell } from "./AppShell";
import { AuthGuard } from "./AuthGuard";

// Every page exists as a placeholder in Phase 1; each phase replaces its placeholder with the real page.
export function AppRoutes() {
  return (
    <Routes>
      <Route path="/sign-in" element={<SignInPage />} />
      <Route element={<AuthGuard />}>
      <Route element={<AppShell />}>
        <Route index element={<OverviewPage />} />
        <Route path="streams" element={<PlaceholderPage icon="radio" phase={4} description="Plan your schedule. Published streams go to Twitch and Discord." what="The calendar, upcoming streams and the stream form arrive with the Twitch connection." />} />
        <Route path="clips" element={<PlaceholderPage icon="film" phase={6} description="Clips and highlights from Twitch, ready to review and share." what="Clips sync from Twitch every few minutes once this phase lands." />} />
        <Route path="community" element={<PlaceholderPage icon="users" phase={8} description="Followers, subscribers and Discord members in one list, with moderation." what="Members, the AutoMod queue and recent activity arrive with community and moderation." />} />
        <Route path="discord" element={<PlaceholderPage icon="discord" phase={7} description="Server stats, stream notifications and TC Bot." what="Connect Discord and TC Bot in this phase." />} />
        <Route path="sessions" element={<PlaceholderPage icon="pad" phase={9} description="Play with your community. Sessions show up in Discord and players get a reminder 30 minutes before start." what="Gaming sessions with slots, waitlists and Discord join buttons." />} />
        <Route path="analytics" element={<PlaceholderPage icon="chart" phase={5} description="See what works: viewers, followers, categories and your best streams." what="Charts fill as streams happen; Twitch has no history from before the hub." />} />
        <Route path="settings/:tab?" element={<PlaceholderPage icon="cog" phase={3} description="Profile, integrations, notifications, appearance and account." what="Settings start with sign-in, team and appearance." />} />
        <Route path="design-system" element={<DesignSystemPage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Route>
      </Route>
    </Routes>
  );
}
