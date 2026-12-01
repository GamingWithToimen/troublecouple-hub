import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { AppRoutes } from "../../app/router";
import { SESSION, jsonResponse, renderWithProviders, signedIn } from "../../test/render";

const CONNECTED = { ...SESSION, integrations: { twitch: "connected", discord: "connected" } };

const SERVER = { name: "TroubleCouple Clubhouse", iconUrl: null, guildId: "42", boostTier: 2, boostCount: 9, createdAt: "2023-03-04T00:00:00Z", members: 3184, online: 248, joinedThisWeek: 41, leftThisWeek: 6 };
const NOTIFICATIONS = {
  onGoLive: true, onScheduleChange: true, onClipViews: true, onRaid: false, goLiveChannelId: "c2", mention: "role:r1",
  template: "Hey {role}! {streamer} is live: **{title}** ({game}). Come hang out 💜", welcomeTemplate: "Welcome {member} to the Clubhouse! Say hi in #general 💜", logChannelId: "c9",
  channels: [{ id: "c1", name: "announcements" }, { id: "c2", name: "live-now" }, { id: "c9", name: "mod-log" }],
  roles: [{ id: "r1", name: "Stream Pings" }, { id: "r2", name: "Moderators" }],
};
const BOT = { state: "online", username: "TC Bot#4410", version: "3.20.2", upSince: "2026-11-10T12:00:00Z", latencyMs: 42, modules: { goLiveAlerts: true, clipFeed: true, welcomeMessages: true, subscriberRoleSync: true, birthdayShoutouts: false } };
const MODERATION = { automodFilter: false, blockUnknownLinks: false, capsFilter: false, raidProtection: false, slowModeGeneral: false, verificationLevel: "medium" };

function open(extra: Parameters<typeof signedIn>[0] = {}, session: typeof SESSION = CONNECTED) {
  const api = signedIn({
    "GET /api/auth/session": () => jsonResponse(session),
    "GET /api/integrations": () => jsonResponse([{ provider: "twitch", state: "connected" }, { provider: "discord", state: session.integrations.discord }]),
    "GET /api/discord/server": () => jsonResponse(SERVER),
    "GET /api/discord/notifications": () => jsonResponse(NOTIFICATIONS),
    "GET /api/discord/bot": () => jsonResponse(BOT),
    "GET /api/discord/channels": () => jsonResponse([{ category: "Community", voice: false, channels: [{ id: "c3", name: "general", type: "text", messagesToday: 1932, share: 100, inVoice: 0 }] }, { category: "Voice", voice: true, channels: [{ id: "v1", name: "Lobby", type: "voice", messagesToday: 0, share: 0, inVoice: 7 }] }]),
    "GET /api/discord/messages/recent": () => jsonResponse([{ author: "NachtUil", bot: false, channel: "general", text: "finale tonight at 20:00", at: "2026-11-28T13:41:00Z" }]),
    "GET /api/discord/roles": () => jsonResponse([{ id: "r3", name: "Twitch Subscriber", color: "#c084fc", members: 146, managed: true, syncedWithTwitch: true }]),
    "GET /api/discord/moderation": () => jsonResponse(MODERATION),
    "GET /api/streams/upcoming": () => jsonResponse([]),
    ...extra,
  });
  renderWithProviders(<AppRoutes />, { path: "/discord", session });
  return api;
}

const calls = (api: ReturnType<typeof open>, method: string, path: string) =>
  api.mock.calls.filter(([url, init]) => String(url) === path && (init?.method ?? "GET") === method);

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

test("shows the connect prompt when Discord is not connected", async () => {
  open({}, SESSION);

  expect(await screen.findByRole("heading", { name: "Connect your Discord server" })).toBeInTheDocument();
  expect(screen.getByRole("button", { name: "Connect Discord" })).toBeInTheDocument();
});

test("the server header shows the prototype's four numbers", async () => {
  open();

  expect(await screen.findByRole("heading", { name: "TroubleCouple Clubhouse" })).toBeInTheDocument();
  expect(screen.getByText("Server boost level 2 · 9 boosts · created March 2023")).toBeInTheDocument();
  expect(screen.getByText("3,184")).toBeInTheDocument();
  expect(screen.getByText("+41")).toBeInTheDocument();
  expect(screen.getByRole("link", { name: "Open in Discord" })).toHaveAttribute("href", "https://discord.com/channels/42");
});

test("the preview updates on every keystroke and inserts variables at the caret", async () => {
  open();
  const message = await screen.findByRole("textbox", { name: "Message" });
  const preview = screen.getByLabelText("Preview in #live-now");
  expect(within(preview).getByText("@Stream Pings")).toHaveClass("mention");

  await userEvent.clear(message);
  await userEvent.type(message, "We are live, ");
  expect(within(preview).getByText("We are live,", { exact: false })).toBeInTheDocument();

  await userEvent.click(screen.getByRole("button", { name: "{streamer}" }));
  expect(message).toHaveValue("We are live, {streamer}");
  expect(within(preview).getByText("We are live, TroubleCouple", { exact: false })).toBeInTheDocument();
});

test("an unknown variable is shown under the message and not saved", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  const api = open({ "PUT /api/discord/notifications": () => jsonResponse(NOTIFICATIONS) });
  const message = await screen.findByRole("textbox", { name: "Message" });

  fireEvent.change(message, { target: { value: "Live with {viewers}" } });
  await act(() => vi.advanceTimersByTimeAsync(700));

  expect(screen.getByText("Unknown variable {viewers}. Use {streamer}, {title}, {game}, {role} or {link}.")).toBeInTheDocument();
  expect(calls(api, "PUT", "/api/discord/notifications")).toHaveLength(0);

  fireEvent.change(message, { target: { value: "Live: {title}" } });
  await act(() => vi.advanceTimersByTimeAsync(700));
  await waitFor(() => expect(calls(api, "PUT", "/api/discord/notifications")).toHaveLength(1));
  expect(JSON.parse(String(calls(api, "PUT", "/api/discord/notifications")[0]?.[1]?.body)).template).toBe("Live: {title}");
});

test("send test reports the channel", async () => {
  open({ "POST /api/discord/notifications/test": () => jsonResponse({ channel: "#mod-log" }, 202) });

  await userEvent.click(await screen.findByRole("button", { name: "Send test" }));

  expect(await screen.findByText("Test message sent")).toBeInTheDocument();
  expect(screen.getByText("Check #mod-log in your Discord server.")).toBeInTheDocument();
});

test("birthday shout-outs is disabled and says coming later", async () => {
  open();

  const birthday = await screen.findByRole("switch", { name: "Birthday shout-outs" });
  expect(birthday).toBeDisabled();
  expect(screen.getByText("Coming later")).toBeInTheDocument();
  expect(screen.getByText("TC Bot#4410")).toBeInTheDocument();
  expect(screen.getByText(/v3\.20\.2 · up \d+ days · 42 ms latency/)).toBeInTheDocument();
});

test("moderation switches save at once", async () => {
  const api = open({ "PUT /api/discord/moderation": (init) => jsonResponse(JSON.parse(String(init?.body))) });

  await userEvent.click(await screen.findByRole("switch", { name: "Excessive caps filter" }));

  await waitFor(() => expect(calls(api, "PUT", "/api/discord/moderation")).toHaveLength(1));
  expect(JSON.parse(String(calls(api, "PUT", "/api/discord/moderation")[0]?.[1]?.body))).toMatchObject({ capsFilter: true, verificationLevel: "medium" });
});

test("recent messages, channels and roles come from the server", async () => {
  open({ "GET /api/discord/messages/recent": () => jsonResponse([]) });

  expect(await screen.findByText("New messages appear here while TC Bot is online.")).toBeInTheDocument();
  expect(screen.getByText("7 in voice")).toBeInTheDocument();
  expect(screen.getByText("1,932")).toBeInTheDocument();
  expect(screen.getByText("Synced with Twitch")).toBeInTheDocument();
  expect(screen.getByRole("button", { name: "New role" })).toBeInTheDocument(); // owner request 30 Nov 2026 replaced D13's link to Discord
});

test("every channel TC Bot posts in can be chosen", async () => {
  const api = open({ "PUT /api/discord/notifications": (init) => jsonResponse({ ...NOTIFICATIONS, ...JSON.parse(String(init?.body)) }) });

  await userEvent.selectOptions(await screen.findByRole("combobox", { name: "Clip feed" }), "c9");

  await waitFor(() => expect(calls(api, "PUT", "/api/discord/notifications")).toHaveLength(1));
  expect(JSON.parse(String(calls(api, "PUT", "/api/discord/notifications")[0]?.[1]?.body))).toMatchObject({ clipChannelId: "c9", goLiveChannelId: "c2" });
  expect(screen.getByRole("combobox", { name: "Schedule post" })).toBeInTheDocument();
  expect(screen.getByRole("combobox", { name: "Welcome messages" })).toBeInTheDocument();
  expect(screen.getByRole("combobox", { name: "Bot log and tests" })).toBeInTheDocument();
});

test("the welcome message can be edited and only knows {member}", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  const api = open({ "PUT /api/discord/notifications": (init) => jsonResponse({ ...NOTIFICATIONS, ...JSON.parse(String(init?.body)) }) });
  const welcome = await screen.findByRole("textbox", { name: "Welcome message" });

  fireEvent.change(welcome, { target: { value: "Hi {title}" } });
  await act(() => vi.advanceTimersByTimeAsync(700));
  expect(screen.getByText("Unknown variable {title}. Use {member}.")).toBeInTheDocument();
  expect(calls(api, "PUT", "/api/discord/notifications")).toHaveLength(0);

  fireEvent.change(welcome, { target: { value: "Welcome {member}, grab a role in #roles!" } });
  await act(() => vi.advanceTimersByTimeAsync(700));
  await waitFor(() => expect(calls(api, "PUT", "/api/discord/notifications")).toHaveLength(1));
  expect(JSON.parse(String(calls(api, "PUT", "/api/discord/notifications")[0]?.[1]?.body)).welcomeTemplate).toBe("Welcome {member}, grab a role in #roles!");
});

test("channels hide the quiet ones and put the busiest first, or follow the server order", async () => {
  localStorage.removeItem("discord.channelOrder");
  open({
    "GET /api/discord/channels": () =>
      jsonResponse([
        { category: "Community", voice: false, channels: [
          { id: "c3", name: "general", type: "text", messagesToday: 2, share: 25, inVoice: 0 },
          { id: "c4", name: "memes", type: "text", messagesToday: 0, share: 0, inVoice: 0 },
        ] },
        { category: "Crew", voice: false, channels: [{ id: "c5", name: "media", type: "text", messagesToday: 8, share: 100, inVoice: 0 }] },
        { category: "Voice", voice: true, channels: [
          { id: "v1", name: "Lobby", type: "voice", messagesToday: 0, share: 0, inVoice: 3 },
          { id: "v2", name: "Movie Night", type: "voice", messagesToday: 0, share: 0, inVoice: 0 },
        ] },
      ]),
  });

  const card = (await screen.findByRole("heading", { name: /Channels/ })).closest(".card") as HTMLElement;
  await within(card).findByText("media");
  const names = () => [...card.querySelectorAll(".chan b")].map((b) => b.textContent);
  expect(names()).toEqual(["media", "general", "Lobby"]);
  expect(within(card).queryByText("memes")).not.toBeInTheDocument();
  expect(within(card).queryByText("Movie Night")).not.toBeInTheDocument();
  expect(within(card).getByRole("button", { name: "Most active" })).toHaveAttribute("aria-pressed", "true");

  await userEvent.click(within(card).getByRole("button", { name: "Server order" }));

  expect(names()).toEqual(["general", "media", "Lobby"]);
  expect(within(card).getByText("Crew")).toBeInTheDocument();
  expect(localStorage.getItem("discord.channelOrder")).toBe("server");
  localStorage.removeItem("discord.channelOrder");
});

test("channels say so when nobody posted today", async () => {
  open({ "GET /api/discord/channels": () => jsonResponse([{ category: "Community", voice: false, channels: [{ id: "c4", name: "memes", type: "text", messagesToday: 0, share: 0, inVoice: 0 }] }]) });

  expect(await screen.findByText("No messages yet today")).toBeInTheDocument();
});

test("blocked storage falls back to most active", async () => {
  vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
    throw new DOMException("blocked", "SecurityError");
  });
  vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
    throw new DOMException("blocked", "SecurityError");
  });
  open();

  expect(await screen.findByRole("button", { name: "Most active" })).toHaveAttribute("aria-pressed", "true");
  await userEvent.click(screen.getByRole("button", { name: "Server order" }));
  expect(screen.getByRole("button", { name: "Server order" })).toHaveAttribute("aria-pressed", "true");
  vi.restoreAllMocks();
});
