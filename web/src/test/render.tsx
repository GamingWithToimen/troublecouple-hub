import { vi } from "vitest";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render } from "@testing-library/react";
import type { ReactElement } from "react";
import { MemoryRouter } from "react-router";
import { ToastProvider } from "../components/ui/Toast";
import { PreferencesProvider } from "../hooks/usePreferences";

/** Renders with the app's providers; queries never retry so error states show immediately. */
export function renderWithProviders(ui: ReactElement, { path = "/", session }: { path?: string; session?: typeof SESSION | null } = {}) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  // Seeding the session lets shell tests render synchronously, as if /api/auth/session had answered.
  if (session !== undefined) queryClient.setQueryData(["session"], session);
  return render(
    <QueryClientProvider client={queryClient}>
      <PreferencesProvider>
        <ToastProvider>
          <MemoryRouter initialEntries={[path]}>{ui}</MemoryRouter>
        </ToastProvider>
      </PreferencesProvider>
    </QueryClientProvider>,
  );
}

export const jsonResponse = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { "Content-Type": status >= 400 ? "application/problem+json" : "application/json" } });

export const SESSION = {
  user: { id: "u1", displayName: "TroubleCouple", twitchLogin: "troublecouple", avatarUrl: null, teamRole: "owner" },
  permissions: ["workspace.delete", "integrations.manage"],
  integrations: { twitch: "connected", discord: "disconnected" },
};

type Handler = (init: RequestInit | undefined) => Response | Promise<Response>;

/**
 * Stubs fetch with a tiny router: keys are "METHOD /path" (query ignored). Unknown routes answer 404 problems.
 * Returns the mock so tests can inspect calls.
 */
export function stubApi(routes: Record<string, Handler>) {
  const mock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = typeof input === "string" ? input : input.toString();
    const key = `${(init?.method ?? "GET").toUpperCase()} ${url.split("?")[0]}`;
    const handler = routes[key];
    return handler ? handler(init) : jsonResponse({ status: 404, title: "Not found" }, 404);
  });
  vi.stubGlobal("fetch", mock);
  return mock;
}

/** A signed-in API whose appearance preferences remember what was saved, like the real one. */
export const signedIn = (extra: Record<string, Handler> = {}) => {
  let prefs: unknown = { theme: "midnight", accent: "purple", density: "comfortable", sidebarCollapsed: false };
  return stubApi({
    "GET /api/auth/session": () => jsonResponse(SESSION),
    "GET /api/workspace": () => jsonResponse({ name: "TroubleCouple", timeZone: "Europe/Amsterdam", twitchChannelLogin: "troublecouple" }),
    "GET /api/me/preferences": () => jsonResponse(prefs),
    "PUT /api/me/preferences": (init) => {
      prefs = JSON.parse(String(init?.body));
      return jsonResponse(prefs);
    },
    ...extra,
  });
};

export const signedOut = (extra: Record<string, Handler> = {}) =>
  stubApi({ "GET /api/auth/session": () => jsonResponse({ status: 401, title: "Sign in to continue" }, 401), ...extra });
