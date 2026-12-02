import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { PreferencesProvider } from "../../hooks/usePreferences";
import { applyRealtime } from "../../lib/realtime";
import { jsonResponse, renderWithProviders, stubApi } from "../../test/render";
import { OverviewPage } from "./OverviewPage";

/** Like renderWithProviders, but hands back the query client so a test can push SignalR messages into it. */
function renderOverview() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={queryClient}>
      <PreferencesProvider>
        <MemoryRouter>
          <OverviewPage />
        </MemoryRouter>
      </PreferencesProvider>
    </QueryClientProvider>,
  );
  return { queryClient };
}

const WORKSPACE = { name: "TroubleCouple", timeZone: "Europe/Amsterdam", twitchChannelLogin: "troublecouple" };
const PERIOD = { avgViewers: 0, peakViewers: 0, followersGained: 0, hoursStreamed: 0, streams: 0 };
const EMPTY_SUMMARY = { current: PERIOD, previous: PERIOD, sparklines: { avgViewers: [], peakViewers: [], followersGained: [], minutesStreamed: [] } };
const OFFLINE = { live: false, streamId: null, title: null, categoryName: null, startedAt: null, viewers: 0, chatPerMinute: 0, followsThisStream: 0 };

afterEach(() => vi.unstubAllGlobals());

test("loads the workspace from the API and greets it", async () => {
  stubApi({ "GET /api/workspace": () => jsonResponse(WORKSPACE) });
  renderWithProviders(<OverviewPage />);

  expect(await screen.findByRole("heading", { level: 2, name: /, TroubleCouple$/ })).toBeInTheDocument();
  expect(fetch).toHaveBeenCalledWith("/api/workspace", expect.anything());
  expect(screen.getByText("twitch.tv/troublecouple")).toBeInTheDocument();
});

test("follows the prototype's layout with honest empty states before Twitch and Discord are connected", async () => {
  stubApi({
    "GET /api/workspace": () => jsonResponse(WORKSPACE),
    "GET /api/analytics/summary": () => jsonResponse(EMPTY_SUMMARY),
    "GET /api/analytics/streams": () => jsonResponse([]),
    "GET /api/live": () => jsonResponse(OFFLINE),
    "GET /api/streams/upcoming": () => jsonResponse([]),
    "GET /api/clips": () => jsonResponse({ items: [] }),
    "GET /api/clips/to-review": () => jsonResponse({ count: 0 }),
    "GET /api/events": () => jsonResponse([]),
  });
  renderWithProviders(<OverviewPage />);
  await screen.findByText("twitch.tv/troublecouple");
  await screen.findByRole("heading", { name: "No streams yet" });
  await screen.findByText("Offline");

  const status = screen.getByRole("region", { name: "Stream status" });
  expect(within(status).getByText("Offline")).toBeInTheDocument();
  expect(within(status).getByRole("heading", { name: "No stream planned yet" })).toBeInTheDocument();

  const week = screen.getByRole("region", { name: /Last 7 days/ });
  for (const kpi of ["Average viewers", "Followers gained", "Peak viewers", "Hours streamed"]) expect(within(week).getByText(kpi)).toBeInTheDocument();
  expect(await within(week).findAllByText("–")).toHaveLength(4);
  for (const action of ["Plan a session", "Announce on Discord", "Review clips", "Held messages"]) {
    expect(within(week).getByRole("link", { name: action })).toBeInTheDocument();
  }

  expect(screen.getByRole("heading", { name: "No streams yet" })).toBeInTheDocument();
  expect(screen.getByRole("heading", { name: "Discord is not connected" })).toBeInTheDocument();
  // Phase 7: the button opens the connect flow on Settings → Integrations.
  expect(screen.getByRole("link", { name: "Connect Discord" })).toHaveAttribute("href", "/settings/integrations?discord=start");
  expect(screen.getByRole("heading", { name: "No clips yet" })).toBeInTheDocument();
  expect(screen.getByRole("heading", { name: "No events planned" })).toBeInTheDocument();
});

test("shows a skeleton while loading", () => {
  vi.stubGlobal("fetch", vi.fn(() => new Promise(() => {})));
  const { container } = renderWithProviders(<OverviewPage />);
  expect(container.querySelector(".sk")).toBeInTheDocument();
});

test("an API failure shows the cause and a retry, and keeps the layout", async () => {
  const fetchMock = vi.fn(async () => jsonResponse({ status: 500, title: "Something went wrong on our side", detail: "Try again in a moment.", traceId: "00-x" }, 500));
  vi.stubGlobal("fetch", fetchMock);
  renderWithProviders(<OverviewPage />);

  const alert = await screen.findByRole("alert");
  expect(alert).toHaveTextContent("Could not load the workspace");
  expect(alert).toHaveTextContent("Something went wrong on our side");
  expect(screen.getByRole("region", { name: "Stream status" })).toBeInTheDocument();

  fetchMock.mockImplementation(async () => jsonResponse(WORKSPACE));
  within(alert).getByRole("button", { name: "Try again" }).click();
  expect(await screen.findByText("twitch.tv/troublecouple")).toBeInTheDocument();
});

test("with a scheduled stream the console counts down to it and links to its form", async () => {
  vi.useFakeTimers({ now: new Date("2026-11-28T13:50:00Z"), toFake: ["Date"] });
  stubApi({
    "GET /api/workspace": () => jsonResponse({ ...WORKSPACE, twitchChannelLogin: "troublecouple2418" }),
    "GET /api/streams/upcoming": () =>
      jsonResponse([
        {
          id: "s1",
          title: "Lethal Company with chat",
          category: { id: "c1", twitchId: "1234", name: "Lethal Company", boxArtUrl: "" },
          startsAt: "2026-11-28T19:00:00Z",
          date: "2026-11-28",
          time: "20:00",
          durationMin: 180,
          status: "scheduled",
          description: "",
          tags: ["English"],
          postDiscordAlert: true,
          cancelReason: null,
          syncStatus: "synced",
          syncError: null,
          stats: null,
          etag: "1",
        },
      ]),
  });
  renderWithProviders(<OverviewPage />);

  expect(await screen.findByRole("heading", { name: "Lethal Company with chat" })).toBeInTheDocument();
  const status = screen.getByRole("region", { name: "Stream status" });
  expect(within(status).getByText("5h 10m")).toBeInTheDocument();
  expect(within(status).getByText("until go-live at 20:00")).toBeInTheDocument();
  expect(within(status).getByText("Next stream · Today, Sat 28 Nov")).toBeInTheDocument();
  expect(within(status).getByRole("link", { name: "Edit stream" })).toHaveAttribute("href", "/streams?stream=s1&edit=1");
  expect(screen.getByText("twitch.tv/troublecouple2418")).toBeInTheDocument();
  vi.useRealTimers();
});

test("the last 7 days show each figure against the 7 days before", async () => {
  const api = stubApi({
    "GET /api/workspace": () => jsonResponse(WORKSPACE),
    "GET /api/analytics/summary": () =>
      jsonResponse({
        ...EMPTY_SUMMARY,
        current: { avgViewers: 212.4, peakViewers: 388, followersGained: 41, hoursStreamed: 7.5, streams: 3 },
        previous: { avgViewers: 180, peakViewers: 400, followersGained: 0, hoursStreamed: 6, streams: 2 },
      }),
  });
  renderWithProviders(<OverviewPage />);

  const week = screen.getByRole("region", { name: /Last 7 days/ });
  expect(await within(week).findByText("212")).toBeInTheDocument();
  expect(within(week).getByText("vs 180").parentElement).toHaveTextContent("▲ 18%");
  expect(within(week).getByText("vs 400").parentElement).toHaveTextContent("▼ 3%");
  expect(within(week).getByText("7.5h")).toBeInTheDocument();
  // No followers the week before: no percentage against zero.
  expect(within(week).getByText("vs 0")).toBeInTheDocument();
  expect(api).toHaveBeenCalledWith("/api/analytics/summary?range=7d", expect.anything());
});

test("the viewers chart shows the last ten streams and compares them with the ten before", async () => {
  const point = (i: number, avg: number) => ({ label: `${i} Nov`, tooltip: `Stream ${i}`, avg, peak: avg * 2, followers: 1, streamId: `p${i}` });
  stubApi({
    "GET /api/workspace": () => jsonResponse(WORKSPACE),
    "GET /api/analytics/streams": () => jsonResponse([...Array.from({ length: 10 }, (_, i) => point(i + 1, 100)), ...Array.from({ length: 10 }, (_, i) => point(i + 11, 125))]),
  });
  renderWithProviders(<OverviewPage />);

  expect(await screen.findByRole("heading", { name: /Viewers are up 25% over your last ten streams/ })).toBeInTheDocument();
  expect(screen.getByRole("img", { name: "Line chart of average and peak viewers for the last ten streams" })).toBeInTheDocument();
  expect(fetch).toHaveBeenCalledWith("/api/analytics/streams?last=20", expect.anything());
});

test("while live the console shows viewers, chat per minute and new follows, and follows liveStats pushes", async () => {
  vi.useFakeTimers({ now: new Date("2026-11-28T14:50:00Z"), toFake: ["Date"] });
  stubApi({
    "GET /api/workspace": () => jsonResponse(WORKSPACE),
    "GET /api/live": () =>
      jsonResponse({ live: true, streamId: "s9", title: "Quota or divorce", categoryName: "Lethal Company", startedAt: "2026-11-28T12:38:00Z", viewers: 236, chatPerMinute: 48, followsThisStream: 12 }),
  });
  const { queryClient } = renderOverview();

  expect(await screen.findByRole("heading", { name: "Quota or divorce" })).toBeInTheDocument();
  const status = screen.getByRole("region", { name: "Stream status" });
  expect(within(status).getByText("Live now · started 13:38")).toBeInTheDocument();
  const kpi = (label: string) => within(status).getByText(label).closest(".kpi");
  expect(kpi("Viewers")).toHaveTextContent("236");
  expect(kpi("Chat / min")).toHaveTextContent("48");
  expect(kpi("New follows")).toHaveTextContent("+12");
  expect(within(status).getByText("· 2h 12m")).toBeInTheDocument();
  expect(within(status).getByRole("link", { name: "Open stream" })).toHaveAttribute("href", "/streams?stream=s9");
  expect(screen.getByText("You are live. 236 people are watching.")).toBeInTheDocument();

  act(() => applyRealtime(queryClient, "liveStats", { ...OFFLINE, live: true, streamId: "s9", title: "Quota or divorce", categoryName: "Lethal Company", startedAt: "2026-11-28T12:38:00Z", viewers: 301, chatPerMinute: 60, followsThisStream: 15 }));
  await waitFor(() => expect(kpi("Viewers")).toHaveTextContent("301"));
  expect(kpi("New follows")).toHaveTextContent("+15");

  act(() => applyRealtime(queryClient, "liveStats", OFFLINE));
  await waitFor(() => expect(within(screen.getByRole("region", { name: "Stream status" })).getByText("Offline")).toBeInTheDocument());
  vi.useRealTimers();
});

const CLIP = {
  kind: "clip",
  game: "Lethal Company",
  creatorName: "pixelpanda_",
  createdAt: "2026-11-27T20:30:00Z",
  durationSec: 28,
  views: 120,
  viewsFirst24h: 90,
  status: "published",
  thumbnailUrl: "",
  url: "https://clips.twitch.tv/x",
  streamId: null,
};

test("recent clips shows the four newest published clips", async () => {
  const items = ["Quota or divorce", "Ghost RIGHT there", "Jump scare", "Raid hype"].map((title, i) => ({ ...CLIP, id: `c${i}`, title }));
  const api = stubApi({
    "GET /api/workspace": () => jsonResponse(WORKSPACE),
    "GET /api/clips": () => jsonResponse({ items, page: 1, totalPages: 1, total: 9, matching: 4, facets: { all: 9, clips: 9, highlights: 0, games: [], totalViews: 480 } }),
  });
  renderWithProviders(<OverviewPage />);

  const card = (await screen.findByRole("heading", { name: /Recent clips/ })).closest(".card") as HTMLElement;
  expect(await within(card).findByText("Quota or divorce")).toBeInTheDocument();
  expect(within(card).getAllByRole("link").filter((a) => a.classList.contains("media"))).toHaveLength(4);
  expect(within(card).getByText("Raid hype").closest("a")).toHaveAttribute("href", "/clips?clip=c3");
  expect(api).toHaveBeenCalledWith("/api/clips?status=published", expect.anything());
});

test("Review clips quick action shows the count", async () => {
  stubApi({ "GET /api/workspace": () => jsonResponse(WORKSPACE), "GET /api/clips/to-review": () => jsonResponse({ count: 3 }) });
  renderWithProviders(<OverviewPage />);

  const week = screen.getByRole("region", { name: /Last 7 days/ });
  expect(await within(week).findByLabelText("3 clips to review")).toHaveTextContent("3");
});

const LIVE = { live: true, streamId: "s9", title: "Quota or divorce", categoryName: "Lethal Company", startedAt: "2026-11-28T12:38:00Z", viewers: 236, chatPerMinute: 48, followsThisStream: 12 };

test("Clip it clips the last 30 seconds and links to Twitch's editor", async () => {
  const api = stubApi({
    "GET /api/workspace": () => jsonResponse(WORKSPACE),
    "GET /api/live": () => jsonResponse(LIVE),
    "POST /api/live/clip": () => jsonResponse({ id: "FiveWords", editUrl: "https://clips.twitch.tv/FiveWords/edit" }),
  });
  renderWithProviders(<OverviewPage />);

  await userEvent.click(await screen.findByRole("button", { name: "Clip it" }));

  expect(await screen.findByText("Clip made")).toBeInTheDocument();
  expect(screen.getByText("Twitch is processing it. It shows up in Content & Clips within a few minutes.")).toBeInTheDocument();
  expect(screen.getByRole("link", { name: "Edit the last clip on Twitch" })).toHaveAttribute("href", "https://clips.twitch.tv/FiveWords/edit");
  expect(api.mock.calls.some(([url, init]) => url === "/api/live/clip" && init?.method === "POST")).toBe(true);
});

test("a clip Twitch refuses explains why", async () => {
  stubApi({
    "GET /api/workspace": () => jsonResponse(WORKSPACE),
    "GET /api/live": () => jsonResponse(LIVE),
    "POST /api/live/clip": () => jsonResponse({ status: 409, title: "Twitch needs one more permission to make clips. Sign out and sign in again with Twitch." }, 409),
  });
  renderWithProviders(<OverviewPage />);

  await userEvent.click(await screen.findByRole("button", { name: "Clip it" }));

  expect(await screen.findByText("Could not make the clip")).toBeInTheDocument();
  expect(screen.getByText("Twitch needs one more permission to make clips. Sign out and sign in again with Twitch.")).toBeInTheDocument();
});

test("overview shows discord activity when connected", async () => {
  const connected = { user: { id: "u1", displayName: "TroubleCouple", twitchLogin: "troublecouple", avatarUrl: null, teamRole: "owner" }, permissions: [], integrations: { twitch: "connected", discord: "connected" } };
  const days = Array.from({ length: 14 }, (_, i) => ({ date: `2026-11-${String(15 + i).padStart(2, "0")}`, messages: 1000 + i * 10 }));
  stubApi({
    "GET /api/workspace": () => jsonResponse(WORKSPACE),
    "GET /api/auth/session": () => jsonResponse(connected),
    "GET /api/discord/activity": () => jsonResponse({ days, online: 248, messagesToday: 1932 }),
    "GET /api/discord/channels": () =>
      jsonResponse([
        { category: "Info", voice: false, channels: [{ id: "a", name: "announcements", type: "text", messagesToday: 86, share: 4, inVoice: 0 }] },
        { category: "Community", voice: false, channels: [
          { id: "g", name: "general", type: "text", messagesToday: 1932, share: 100, inVoice: 0 },
          { id: "m", name: "memes", type: "text", messagesToday: 612, share: 32, inVoice: 0 },
          { id: "c", name: "clips", type: "text", messagesToday: 241, share: 12, inVoice: 0 },
          { id: "p", name: "pets", type: "text", messagesToday: 97, share: 5, inVoice: 0 },
        ] },
      ]),
  });
  renderWithProviders(<OverviewPage />, { session: connected as never });

  const card = (await screen.findByRole("heading", { name: /Discord activity/ })).closest("section") as HTMLElement;
  expect(await within(card).findByText("248")).toBeInTheDocument();
  expect(within(card).getAllByText("1,932")).toHaveLength(2); // messages today, and #general
  expect(within(card).getByRole("img", { name: "Bar chart of Discord messages per day, last 14 days" })).toBeInTheDocument();
  expect(within(card).getByText("general")).toBeInTheDocument();
  expect(within(card).getByText("memes")).toBeInTheDocument();
  expect(within(card).queryByText("pets")).not.toBeInTheDocument();
});

test("overview lists the next four community events", async () => {
  const names = ["Movie night", "Minecraft build", "Viewer games", "Raid party", "Too far away"];
  stubApi({
    "GET /api/workspace": () => jsonResponse(WORKSPACE),
    "GET /api/events": () =>
      jsonResponse(names.map((name, i) => ({ id: `e${i}`, name, type: i === 1 ? "gaming_session" : "discord_event", startsAt: `2026-12-1${i}T19:30:00Z`, discordEventId: null }))),
  });
  renderWithProviders(<OverviewPage />);

  const card = (await screen.findByRole("heading", { name: "Upcoming community events" })).closest(".card") as HTMLElement;
  expect(await within(card).findByText("Movie night")).toBeInTheDocument();
  expect(within(card).getByText("Thu 20:30 · Discord event")).toBeInTheDocument();
  expect(within(card).getByText("Fri 20:30 · Gaming session")).toBeInTheDocument();
  expect(within(card).getByText("Raid party")).toBeInTheDocument();
  expect(within(card).queryByText("Too far away")).not.toBeInTheDocument();
});

const SESSION_USER = { user: { id: "u1", displayName: "TroubleCouple", twitchLogin: "troublecouple", avatarUrl: null, teamRole: "owner" }, permissions: [], integrations: { twitch: "connected", discord: "disconnected" } };
const ALL_EMPTY = {
  "GET /api/workspace": () => jsonResponse(WORKSPACE),
  "GET /api/live": () => jsonResponse(OFFLINE),
  "GET /api/streams/upcoming": () => jsonResponse([]),
  "GET /api/analytics/summary": () => jsonResponse(EMPTY_SUMMARY),
  "GET /api/analytics/streams": () => jsonResponse([]),
  "GET /api/clips": () => jsonResponse({ items: [], page: 1, totalPages: 1, total: 0, matching: 0, facets: {} }),
  "GET /api/clips/to-review": () => jsonResponse({ count: 0 }),
  "GET /api/moderation/queue/count": () => jsonResponse({ count: 0 }),
  "GET /api/events": () => jsonResponse([]),
};
const failed = () => jsonResponse({ status: 500, title: "Something went wrong on our side" }, 500);
const showOverview = (routes: Parameters<typeof stubApi>[0] = {}) => {
  stubApi({ ...ALL_EMPTY, ...routes });
  return renderWithProviders(<OverviewPage />, { session: SESSION_USER as never });
};

test("while loading nothing claims to be offline or empty", async () => {
  vi.stubGlobal("fetch", vi.fn(() => new Promise(() => {})));
  renderWithProviders(<OverviewPage />, { session: SESSION_USER as never });
  for (const claim of ["Offline", "No stream planned yet", "No clips yet", "No events planned", "No streams yet"]) expect(screen.queryByText(claim)).toBeNull();
  expect(screen.getByRole("region", { name: "Stream status" })).toHaveAttribute("aria-busy", "true");
});

test("an unknown live status is not shown as offline and can be retried", async () => {
  let down = true;
  showOverview({ "GET /api/live": () => (down ? failed() : jsonResponse(OFFLINE)) });
  const status = screen.getByRole("region", { name: "Stream status" });
  expect(await within(status).findByText("Could not load the stream status")).toBeInTheDocument();
  expect(screen.queryByText("Offline")).toBeNull();
  expect(screen.queryByText(/No stream planned yet/)).toBeNull();
  down = false;
  await userEvent.click(within(status).getByRole("button", { name: "Try again" }));
  expect(await screen.findByText("Offline")).toBeInTheDocument();
});

test("a known next stream stays visible when the live status is unknown", async () => {
  const next = { id: "s1", title: "Ghost night", category: null, startsAt: new Date(Date.now() + 864e5).toISOString(), date: "", time: "", durationMin: 60, status: "scheduled", description: "", tags: [], postDiscordAlert: false, cancelReason: null, syncStatus: "synced", syncError: null, stats: null, etag: "1" };
  showOverview({ "GET /api/live": failed, "GET /api/streams/upcoming": () => jsonResponse([next]) });
  expect(await screen.findByRole("heading", { name: "Ghost night" })).toBeInTheDocument();
  expect(screen.getByText(/Could not check whether you are live/)).toBeInTheDocument();
  expect(screen.queryByText("Offline")).toBeNull();
});

test("Discord activity that fails can be retried", async () => {
  stubApi({ ...ALL_EMPTY, "GET /api/discord/activity": failed });
  renderWithProviders(<OverviewPage />, { session: { ...SESSION_USER, integrations: { twitch: "connected", discord: "connected" } } as never });
  expect(await screen.findByText("Could not load Discord activity")).toBeInTheDocument();
});

test.each([
  ["GET /api/streams/upcoming", "Could not load your streams", "No stream planned yet"],
  ["GET /api/clips", "Could not load your clips", "No clips yet"],
  ["GET /api/events", "Could not load your events", "No events planned"],
  ["GET /api/analytics/streams", "Could not load your viewers", "No streams yet"],
])("%s failing says so instead of showing nothing", async (route, message, claim) => {
  showOverview({ [route]: failed, "GET /api/analytics/summary": failed });
  const title = await screen.findByText(message);
  expect(screen.queryByRole("heading", { name: claim })).toBeNull();
  expect(within(title.parentElement as HTMLElement).getByRole("button", { name: "Try again" })).toBeInTheDocument();
});

test("the last 7 days can be retried", async () => {
  let down = true;
  showOverview({ "GET /api/analytics/summary": () => (down ? failed() : jsonResponse({ ...EMPTY_SUMMARY, current: { ...PERIOD, avgViewers: 12, streams: 1 } })) });
  const week = screen.getByRole("region", { name: /Last 7 days/ });
  await userEvent.click(await within(week).findByRole("button", { name: "Try again" }));
  down = false;
  await userEvent.click(await within(week).findByRole("button", { name: "Try again" }));
  expect(await within(week).findByText("12")).toBeInTheDocument();
});

test("a failed refresh keeps the live numbers and says they are old", async () => {
  const { queryClient } = (() => {
    stubApi({ ...ALL_EMPTY, "GET /api/live": failed });
    return renderOverview();
  })();
  await screen.findByText("Could not load the stream status");
  act(() => applyRealtime(queryClient, "liveStats", { ...OFFLINE, live: true, title: "Quota night", viewers: 31 }));
  expect(await screen.findByText("Quota night")).toBeInTheDocument();
  const status = screen.getByRole("region", { name: "Stream status" });
  expect(within(status).queryByText(/Not refreshing/)).toBeNull();
  await act(() => queryClient.refetchQueries({ queryKey: ["live"] }));
  expect(await within(status).findByText(/Not refreshing\. Last update \d\d:\d\d/)).toBeInTheDocument();
  expect(within(status).getByText("Quota night")).toBeInTheDocument();
});

test("unknown counts show a dash, not zero", async () => {
  showOverview({ "GET /api/clips/to-review": failed, "GET /api/moderation/queue/count": failed });
  expect(await screen.findByLabelText("Held messages: could not load")).toHaveTextContent("–");
  expect(screen.getByLabelText("Clips to review: could not load")).toHaveTextContent("–");
  expect(screen.queryByText(/Nothing is waiting for you/)).toBeNull();
});

test("the greeting says what is waiting, with links", async () => {
  showOverview({ "GET /api/clips/to-review": () => jsonResponse({ count: 2 }), "GET /api/moderation/queue/count": () => jsonResponse({ count: 1 }) });
  expect(await screen.findByRole("link", { name: "2 clips" })).toHaveAttribute("href", "/clips?status=processing");
  expect(screen.getByRole("link", { name: "1 held chat message" })).toHaveAttribute("href", "/community");
  expect(screen.getByText(/are waiting for you\./)).toBeInTheDocument();
});

test("one waiting item is singular; none says so", async () => {
  const first = showOverview({ "GET /api/clips/to-review": () => jsonResponse({ count: 1 }) });
  expect(await screen.findByRole("link", { name: "1 clip" })).toBeInTheDocument();
  expect(screen.getByText(/is waiting for you\./)).toBeInTheDocument();
  first.unmount();
  showOverview();
  expect(await screen.findByText(/Nothing is waiting for you\./)).toBeInTheDocument();
});

test("while live, reviewing held messages sits in the console and scheduling steps back", async () => {
  showOverview({ "GET /api/live": () => jsonResponse({ ...OFFLINE, live: true, title: "Quota night", viewers: 31 }), "GET /api/moderation/queue/count": () => jsonResponse({ count: 3 }) });
  await screen.findByText("Quota night");
  const status = screen.getByRole("region", { name: "Stream status" });
  expect(await within(status).findByRole("link", { name: "Review held (3)" })).toHaveAttribute("href", "/community");
  for (const link of screen.getAllByRole("link", { name: "Schedule stream" })) expect(link).not.toHaveClass("pri");
});
