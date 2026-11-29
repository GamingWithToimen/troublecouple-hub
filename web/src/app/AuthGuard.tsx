import { useEffect, useRef } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Navigate, Outlet, useLocation } from "react-router";
import { Alert } from "../components/ui/Alert";
import { Button } from "../components/ui/Button";
import { Spinner } from "../components/ui/Skeleton";
import { useToast } from "../components/ui/Toast";
import { useSession } from "../features/auth/api";
import { clipToast, type ClipsChanged } from "../features/clips/notify";
import type { NotificationPreferences } from "../features/settings/api";
import { usePreferences, type Preferences } from "../hooks/usePreferences";
import { apiGet, apiSend } from "../lib/api/client";
import { connectRealtime } from "../lib/realtime";

/** Every hub page needs the session; signed-out visitors go to /sign-in and come back afterwards. */
export function AuthGuard() {
  const session = useSession();
  const location = useLocation();

  if (session.isPending) {
    return (
      <div style={{ height: "100%", display: "grid", placeItems: "center" }}>
        <Spinner label="Opening TroubleCouple Hub…" />
      </div>
    );
  }
  if (session.isError) {
    return (
      <div style={{ height: "100%", display: "grid", placeItems: "center", padding: 24 }}>
        <Alert tone="error" title="Could not reach the hub" action={<Button size="sm" onClick={() => void session.refetch()}>Try again</Button>}>
          {session.error.message}
        </Alert>
      </div>
    );
  }
  if (!session.data) {
    return <Navigate to={`/sign-in?returnUrl=${encodeURIComponent(location.pathname + location.search)}`} replace />;
  }

  return (
    <>
      <PreferencesSync />
      <Realtime />
      <Outlet />
    </>
  );
}

/** Appearance is stored per user (roadmap Phase 3): load it once, then save every change. */
function PreferencesSync() {
  const { preferences, update } = usePreferences();
  const server = useQuery({ queryKey: ["me", "preferences"], queryFn: ({ signal }) => apiGet<Preferences>("/api/me/preferences", signal), staleTime: Infinity });
  const loaded = useRef(false);
  const last = useRef<string | null>(null);

  useEffect(() => {
    if (server.data && !loaded.current) {
      loaded.current = true;
      last.current = JSON.stringify(server.data);
      update(server.data);
    }
  }, [server.data, update]);

  useEffect(() => {
    if (!loaded.current) return;
    const body = { theme: preferences.theme, accent: preferences.accent, density: preferences.density, sidebarCollapsed: preferences.sidebarCollapsed };
    const json = JSON.stringify(body);
    if (json === last.current) return;
    last.current = json;
    void apiSend("PUT", "/api/me/preferences", body).catch(() => {
      // The change still applies in this browser; the next change retries the save.
      last.current = null;
    });
  }, [preferences]);

  return null;
}

/** One SignalR connection while signed in (architecture.md §7). Unit tests run without a server, so it stays off there. */
function Realtime() {
  const client = useQueryClient();
  const toast = useToast();
  useEffect(() => {
    if (import.meta.env.MODE === "test") return undefined;
    return connectRealtime(client, (message, payload) => {
      if (message !== "clipsChanged") return;
      void client
        .fetchQuery({ queryKey: ["/api/me/notification-preferences"], queryFn: ({ signal }) => apiGet<NotificationPreferences>("/api/me/notification-preferences", signal), staleTime: 60_000 })
        .then((prefs) => {
          const t = clipToast(payload as ClipsChanged, prefs);
          if (t) toast(t);
        })
        .catch(() => {
          // Without the preferences there is no toast; the clip lists still refresh.
        });
    });
  }, [client, toast]);
  return null;
}
