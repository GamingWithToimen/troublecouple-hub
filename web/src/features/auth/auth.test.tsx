import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Route, Routes, useLocation } from "react-router";
import { AppRoutes } from "../../app/router";
import { ApiError, apiSend } from "../../lib/api/client";
import { jsonResponse, renderWithProviders, signedIn, signedOut } from "../../test/render";

afterEach(() => {
  vi.unstubAllGlobals();
  document.cookie = "XSRF-TOKEN=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/";
});

const Where = () => {
  const l = useLocation();
  return <p data-testid="where">{l.pathname + l.search}</p>;
};

test("signed out: every hub page sends you to sign-in and remembers where you were going", async () => {
  signedOut();
  renderWithProviders(
    <>
      <AppRoutes />
      <Routes>
        <Route path="*" element={<Where />} />
      </Routes>
    </>,
    { path: "/streams?view=list" },
  );

  await waitFor(() => expect(screen.getByTestId("where")).toHaveTextContent("/sign-in?returnUrl=%2Fstreams%3Fview%3Dlist"));
});

test("sign-in starts the Twitch flow with the return address", async () => {
  signedOut();
  renderWithProviders(<AppRoutes />, { path: "/sign-in?returnUrl=%2Fstreams" });

  const link = await screen.findByRole("link", { name: /Continue with Twitch/ });
  expect(link).toHaveAttribute("href", "/api/auth/login/twitch?returnUrl=%2Fstreams");
});

test("a refused account sees why", async () => {
  signedOut();
  renderWithProviders(<AppRoutes />, { path: "/sign-in?error=not_allowed" });

  expect(await screen.findByRole("alert")).toHaveTextContent("That Twitch account can't open this hub");
});

test("first sign-in shows the setup step: Twitch done, Discord next, then the dashboard", async () => {
  signedIn();
  renderWithProviders(<AppRoutes />, { path: "/sign-in?step=setup" });

  expect(await screen.findByText("Signed in as troublecouple")).toBeInTheDocument();
  expect(screen.getByText("Connect Twitch").closest(".sstep")).toHaveClass("done");
  expect(screen.getByText("Connect Discord").closest(".sstep")).not.toHaveClass("done");
  expect(screen.queryByText(/Invite your co-host/)).not.toBeInTheDocument();
  expect(screen.getByRole("link", { name: "Go to dashboard" })).toHaveAttribute("href", "/");
});

test("signed in: the account menu shows the real account and signs out with the antiforgery header", async () => {
  document.cookie = "XSRF-TOKEN=token-123; path=/";
  const api = signedIn({ "POST /api/auth/logout": () => new Response(null, { status: 204 }) });
  renderWithProviders(
    <>
      <AppRoutes />
      <Routes>
        <Route path="*" element={<Where />} />
      </Routes>
    </>,
  );

  await userEvent.click(await screen.findByRole("button", { name: /Account menu/ }));
  const menu = screen.getByRole("menu");
  expect(within(menu).getAllByText("TroubleCouple").length).toBeGreaterThan(0);
  await userEvent.click(within(menu).getByRole("menuitem", { name: /Sign out/ }));

  await waitFor(() => expect(screen.getByTestId("where")).toHaveTextContent("/sign-in"));
  const logout = api.mock.calls.find(([, init]) => init?.method === "POST");
  expect((logout?.[1]?.headers as Record<string, string>)["X-XSRF-TOKEN"]).toBe("token-123");
});

test("appearance comes from the server and changes are saved there", async () => {
  const api = signedIn({
    "GET /api/me/preferences": () => jsonResponse({ theme: "oled", accent: "cyan", density: "compact", sidebarCollapsed: false }),
    "PUT /api/me/preferences": (init) => jsonResponse(JSON.parse(String(init?.body))),
  });
  renderWithProviders(<AppRoutes />);

  await waitFor(() => expect(document.documentElement.dataset.accent).toBe("cyan"));
  expect(document.documentElement.dataset.bg).toBe("oled");

  await userEvent.click(screen.getByRole("button", { name: "Collapse sidebar" }));
  await waitFor(() => expect(api.mock.calls.some(([, init]) => init?.method === "PUT")).toBe(true));
  const put = api.mock.calls.find(([, init]) => init?.method === "PUT");
  expect(JSON.parse(String(put?.[1]?.body))).toEqual({ theme: "oled", accent: "cyan", density: "compact", sidebarCollapsed: true });
});

test("apiSend returns field errors from a validation problem", async () => {
  vi.stubGlobal("fetch", vi.fn(async () => jsonResponse({ status: 400, title: "Check the highlighted fields", errors: { displayName: ["Display name cannot be empty"] } }, 400)));

  const error = await apiSend("PUT", "/api/me/profile", {}).catch((e: unknown) => e);

  expect(error).toBeInstanceOf(ApiError);
  expect((error as ApiError).errors).toEqual({ displayName: ["Display name cannot be empty"] });
});
