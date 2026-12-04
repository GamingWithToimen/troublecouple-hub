import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { AppRoutes } from "../../app/router";
import { SESSION, jsonResponse, renderWithProviders, signedIn } from "../../test/render";

afterEach(() => vi.unstubAllGlobals());

const PROFILE = { displayName: "TroubleCouple", twitchLogin: "troublecouple", avatarUrl: null, bio: "", language: "en", timeZone: "Europe/Amsterdam", pronouns: null };
const EVENTS = ["stream_starts_soon", "new_follower", "new_subscriber", "new_clip", "automod_held", "session_joined", "integration_attention", "weekly_report"];

const open = (path: string, extra: Parameters<typeof signedIn>[0] = {}) => {
  const api = signedIn(extra);
  renderWithProviders(<AppRoutes />, { path, session: SESSION });
  return api;
};

test("the sub navigation has the five sections and follows the address", async () => {
  open("/settings/appearance");
  const nav = await screen.findByRole("navigation", { name: "Settings sections" });
  expect(within(nav).getAllByRole("link").map((l) => l.textContent)).toEqual(["Profile", "Integrations", "Notifications", "Appearance", "Account"]);
  expect(within(nav).getByRole("link", { name: "Appearance" })).toHaveAttribute("aria-current", "page");
});

test("profile loads, shows server field errors under the fields, and saves", async () => {
  let saved: unknown;
  open("/settings/profile", {
    "GET /api/me/profile": () => jsonResponse(PROFILE),
    "PUT /api/me/profile": (init) => {
      const body = JSON.parse(String(init?.body)) as { displayName: string };
      if (!body.displayName.trim()) return jsonResponse({ status: 400, title: "Check the highlighted fields", errors: { displayName: ["Display name cannot be empty"] } }, 400);
      saved = body;
      return jsonResponse({ ...PROFILE, ...body });
    },
  });

  const name = await screen.findByLabelText("Display name");
  expect(name).toHaveValue("TroubleCouple");
  expect(screen.getByLabelText("Twitch handle")).toBeDisabled();
  expect(screen.queryByText(/Upload image/)).not.toBeInTheDocument();
  expect(screen.getByText("Shown to your team · 300 characters max")).toBeInTheDocument();

  await userEvent.clear(name);
  await userEvent.click(screen.getByRole("button", { name: "Save changes" }));
  expect(await screen.findByText("Display name cannot be empty")).toBeInTheDocument();
  expect(name).toHaveAttribute("aria-invalid", "true");

  await userEvent.type(name, "Trouble");
  await userEvent.type(screen.getByLabelText("Bio"), "Co-op chaos.");
  await userEvent.click(screen.getByRole("button", { name: "Save changes" }));
  await waitFor(() => expect(saved).toEqual({ displayName: "Trouble", bio: "Co-op chaos.", language: "en", timeZone: "Europe/Amsterdam", pronouns: "" }));
  expect(await screen.findByText("Profile saved")).toBeInTheDocument();
});

test("integrations show the real state and account, without invented sync times", async () => {
  open("/settings/integrations", {
    "GET /api/integrations": () =>
      jsonResponse([
        { provider: "twitch", state: "connected", accountName: "troublecouple", connectedAt: "2026-11-28T17:00:00Z", permissionCount: 10, lastErrorMessage: null },
        { provider: "discord", state: "disconnected", accountName: null, connectedAt: null, permissionCount: 0, lastErrorMessage: null },
        { provider: "youtube", state: "unavailable", accountName: null, connectedAt: null, permissionCount: 0, lastErrorMessage: null },
        { provider: "kick", state: "unavailable", accountName: null, connectedAt: null, permissionCount: 0, lastErrorMessage: null },
      ]),
  });

  const twitch = (await screen.findByRole("heading", { name: /Twitch/ })).closest(".integ") as HTMLElement;
  expect(twitch).toHaveClass("connected");
  expect(within(twitch).getByText("troublecouple")).toBeInTheDocument();
  expect(within(twitch).getByText("10 permissions")).toBeInTheDocument();
  expect(screen.queryByText(/Synced 4 min ago/)).not.toBeInTheDocument();
  expect(screen.getByRole("heading", { name: /YouTube/ }).closest(".integ")).toHaveClass("unavailable");
});

test("notifications: email is shown but cannot be turned on; changes are saved", async () => {
  let saved: { events: { event: string; inApp: boolean }[]; quietHoursEnabled: boolean } | undefined;
  open("/settings/notifications", {
    "GET /api/me/notification-preferences": () =>
      jsonResponse({ events: EVENTS.map((event) => ({ event, inApp: true, email: false, discordDm: false })), quietHoursEnabled: true, quietHoursStart: "01:00", quietHoursEnd: "09:00" }),
    "PUT /api/me/notification-preferences": (init) => {
      saved = JSON.parse(String(init?.body)) as typeof saved;
      return jsonResponse({ ...saved, quietHoursStart: "01:00", quietHoursEnd: "09:00" });
    },
  });

  const follower = await screen.findByRole("checkbox", { name: "New follower, In-app" });
  expect(screen.getByRole("checkbox", { name: "New follower, Email" })).toBeDisabled();
  await userEvent.click(follower);
  await userEvent.click(screen.getByRole("switch", { name: "Quiet hours" }));
  await userEvent.click(screen.getByRole("button", { name: "Save preferences" }));

  await waitFor(() => expect(saved?.quietHoursEnabled).toBe(false));
  expect(saved?.events.find((e) => e.event === "new_follower")?.inApp).toBe(false);
  expect(await screen.findByText("Notification settings saved")).toBeInTheDocument();
});

test("appearance applies instantly", async () => {
  open("/settings/appearance");
  await userEvent.click(screen.getByRole("button", { name: "Magenta" }));
  expect(document.documentElement.dataset.accent).toBe("magenta");
  await userEvent.click(screen.getByRole("button", { name: /OLED black/ }));
  expect(document.documentElement.dataset.bg).toBe("oled");
  expect(screen.getByRole("button", { name: /Light \(coming soon\)/ })).toBeDisabled();
});

test("account: Twitch sign-in instead of email and password, and the team list from the API", async () => {
  open("/settings/account", {
    "GET /api/team": () => jsonResponse([{ id: "u1", displayName: "TroubleCouple", avatarUrl: null, teamRole: "owner", access: "Full access" }]),
  });

  expect(await screen.findByText("Full access")).toBeInTheDocument();
  expect(screen.getByText("Owner", { selector: ".bd" })).toBeInTheDocument();
  expect(screen.getByText(/Signed in with Twitch as troublecouple/)).toBeInTheDocument();
  expect(screen.queryByLabelText("Email")).not.toBeInTheDocument();
  expect(screen.queryByRole("button", { name: /Invite/ })).not.toBeInTheDocument();
});

test("delete workspace: the name must be typed, then everything goes and the app returns to sign-in", async () => {
  const api = open("/settings/account", {
    "GET /api/team": () => jsonResponse([]),
    "GET /api/workspace": () => jsonResponse({ name: "TroubleCouple", timeZone: "Europe/Amsterdam", twitchChannelLogin: "troublecouple" }),
    "DELETE /api/workspace": () => new Response(null, { status: 204 }),
  });

  const zone = (await screen.findByRole("heading", { name: "Danger zone" })).closest(".card") as HTMLElement;
  await userEvent.click(within(zone).getByRole("button", { name: "Delete" }));
  const dialog = await screen.findByRole("dialog", { name: "Delete workspace?" });
  const confirm = within(dialog).getByRole("button", { name: "Delete workspace" });
  expect(confirm).toBeDisabled();

  await userEvent.type(within(dialog).getByLabelText(/Type TroubleCouple to confirm/), "Trouble");
  expect(confirm).toBeDisabled();
  await userEvent.type(within(dialog).getByLabelText(/Type TroubleCouple to confirm/), "Couple");
  await userEvent.click(confirm);

  await waitFor(() =>
    expect(api.mock.calls.some(([url, init]) => url === "/api/workspace" && init?.method === "DELETE" && init.body === JSON.stringify({ confirmName: "TroubleCouple" }))).toBe(true),
  );
  expect(await screen.findByText("Continue with Twitch")).toBeInTheDocument();
});

test("delete workspace is not offered without the permission", async () => {
  signedIn({ "GET /api/team": () => jsonResponse([]) });
  renderWithProviders(<AppRoutes />, { path: "/settings/account", session: { ...SESSION, permissions: [] } });

  expect(await screen.findByText(/Signed in with Twitch/)).toBeInTheDocument();
  expect(screen.queryByRole("heading", { name: "Danger zone" })).not.toBeInTheDocument();
});

const TWITCH_CONNECTED = { provider: "twitch", state: "connected", accountName: "troublecouple2418", connectedAt: "2026-11-28T17:00:00Z", permissionCount: 10, lastErrorMessage: null, lastSyncAt: null };

test("Sync now checks Twitch and reports the result", async () => {
  const api = open("/settings/integrations", {
    "GET /api/integrations": () => jsonResponse([TWITCH_CONNECTED]),
    "POST /api/integrations/twitch/sync": () => jsonResponse({ ...TWITCH_CONNECTED, lastSyncAt: new Date().toISOString() }),
  });

  await userEvent.click(await screen.findByRole("button", { name: "Sync now" }));

  expect(await screen.findByText("Twitch synced")).toBeInTheDocument();
  expect(api.mock.calls.some(([url, init]) => url === "/api/integrations/twitch/sync" && init?.method === "POST")).toBe(true);
});

test("Disconnect offers Undo, which restores Twitch", async () => {
  const api = open("/settings/integrations", {
    "GET /api/integrations": () => jsonResponse([TWITCH_CONNECTED]),
    "DELETE /api/integrations/twitch": () => new Response(null, { status: 204 }),
    "POST /api/integrations/twitch/restore": () => jsonResponse(TWITCH_CONNECTED),
  });

  await userEvent.click(await screen.findByRole("button", { name: "Disconnect" }));
  expect(await screen.findByText("Twitch disconnected")).toBeInTheDocument();
  await userEvent.click(screen.getByRole("button", { name: "Undo" }));

  await waitFor(() => expect(api.mock.calls.some(([url, init]) => url === "/api/integrations/twitch/restore" && init?.method === "POST")).toBe(true));
});

test("Connect Discord opens the connect flow (phase 7)", async () => {
  open("/settings/integrations", {
    "GET /api/integrations": () => jsonResponse([TWITCH_CONNECTED, { provider: "discord", state: "disconnected", accountName: null, connectedAt: null, permissionCount: 0, lastErrorMessage: null }]),
  });

  await userEvent.click(await screen.findByRole("button", { name: "Connect Discord" }));

  expect(await screen.findByRole("dialog", { name: "Connect Discord" })).toBeInTheDocument();
});

test("notifications: Discord DMs go to at most two chosen server members", async () => {
  let saved: { dmRecipientIds: string[] } | undefined;
  open("/settings/notifications", {
    "GET /api/me/notification-preferences": () =>
      jsonResponse({
        events: EVENTS.map((event) => ({ event, inApp: true, email: false, discordDm: true })),
        quietHoursEnabled: true,
        quietHoursStart: "01:00",
        quietHoursEnd: "09:00",
        dmRecipients: [{ discordUserId: "501", name: "tijme" }],
      }),
    "GET /api/me/dm-candidates": () =>
      jsonResponse([
        { discordUserId: "501", name: "tijme" },
        { discordUserId: "502", name: "partner" },
      ]),
    "PUT /api/me/notification-preferences": (init) => {
      saved = JSON.parse(String(init?.body)) as typeof saved;
      return jsonResponse({ ...saved, quietHoursStart: "01:00", quietHoursEnd: "09:00", dmRecipients: [{ discordUserId: "502", name: "partner" }] });
    },
  });

  await userEvent.type(await screen.findByRole("searchbox", { name: "Send Discord DMs to" }), "part");
  expect(screen.queryByRole("button", { name: "Add tijme" })).toBeNull();
  await userEvent.click(await screen.findByRole("button", { name: "Add partner" }));
  expect(screen.queryByRole("searchbox", { name: "Send Discord DMs to" })).toBeNull();
  await userEvent.click(screen.getByRole("button", { name: "Remove tijme" }));
  await userEvent.click(screen.getByRole("button", { name: "Save preferences" }));
  await waitFor(() => expect(saved?.dmRecipientIds).toEqual(["502"]));
});
