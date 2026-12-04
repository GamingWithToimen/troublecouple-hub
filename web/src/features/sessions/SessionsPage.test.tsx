import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { AppRoutes } from "../../app/router";
import { SESSION, jsonResponse, renderWithProviders, signedIn } from "../../test/render";
import type { SessionCard, SessionDetail } from "./api";

const card = (over: Partial<SessionCard>): SessionCard => ({
  id: "g1",
  title: "Viewer crew #12: after-stream run",
  game: { id: "c1", name: "Lethal Company", boxArtUrl: "" },
  startsAt: "2026-11-28T22:15:00Z",
  platform: "pc",
  maxPlayers: 4,
  joined: 2,
  waiting: 0,
  status: "scheduled",
  shownStatus: "soon",
  host: { id: "u1", name: "TroubleCouple" },
  voice: { id: "v1", name: "Squad 1" },
  audience: "subscribers",
  notes: "Quick three-moon run after tonight's stream.",
  players: [{ name: "NachtUil", avatarUrl: null }, { name: "LunaByte", avatarUrl: null }],
  me: null,
  myPosition: null,
  result: null,
  mvp: null,
  ...over,
});

const UPCOMING = [
  card({}),
  card({ id: "g2", title: "Clubhouse server: winter village", game: { id: "c2", name: "Minecraft", boxArtUrl: "" }, startsAt: "2026-11-29T14:00:00Z", maxPlayers: 20, joined: 14, shownStatus: "open" }),
  card({ id: "g3", title: "5v5 customs: Clubhouse vs Mods", game: { id: "c3", name: "Valorant", boxArtUrl: "" }, startsAt: "2026-12-02T19:30:00Z", maxPlayers: 10, joined: 10, waiting: 2, shownStatus: "full" }),
];

const PAST = [card({ id: "p1", title: "Operation: Snowball", game: { id: "c4", name: "Helldivers 2", boxArtUrl: "" }, startsAt: "2026-11-22T14:00:00Z", joined: 4, status: "completed", result: "3 of 4 missions cleared", mvp: { name: "kaasbaas" } })];

const detail = (c: SessionCard, over: Partial<SessionDetail> = {}): SessionDetail => ({
  ...c,
  etag: "1",
  playersAll: [
    { participantId: "p-host", name: "TroubleCouple", avatarUrl: null, host: true, me: true, source: "hub" },
    { participantId: "p-luna", name: "LunaByte", avatarUrl: null, host: false, me: false, source: "discord" },
  ],
  waitlist: [],
  discordUrl: "https://discord.com/channels/42/7/9",
  ...over,
});

beforeEach(() => {
  vi.useFakeTimers({ now: new Date("2026-11-28T13:50:00Z"), toFake: ["Date"] });
});

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

function open(path = "/sessions", extra: Parameters<typeof signedIn>[0] = {}, lists: { upcoming?: SessionCard[]; mine?: SessionCard[]; past?: SessionCard[] } = {}) {
  const api = signedIn({
    "GET /api/sessions": (init) => {
      void init;
      return jsonResponse([]);
    },
    ...extra,
  });
  // The tab is in the query string, which the stub router ignores: answer by URL.
  const base = api.getMockImplementation();
  api.mockImplementation(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    if (url.startsWith("/api/sessions?tab=")) {
      const tab = url.split("tab=")[1] as "upcoming" | "mine" | "past";
      return jsonResponse((tab === "upcoming" ? lists.upcoming : tab === "mine" ? lists.mine : lists.past) ?? (tab === "upcoming" ? UPCOMING : tab === "past" ? PAST : []));
    }

    return (base as NonNullable<typeof base>)(input, init);
  });
  renderWithProviders(<AppRoutes />, { path, session: SESSION });
  return api;
}

test("upcoming shows the next session as the hero and the rest as cards", async () => {
  open();

  const hero = (await screen.findByText("Next session · Today at 23:15")).closest(".hero") as HTMLElement;
  expect(within(hero).getByRole("heading", { name: "Viewer crew #12: after-stream run" })).toBeInTheDocument();
  expect(within(hero).getByText("Voice: Squad 1")).toBeInTheDocument();
  expect(within(hero).getByText("Subscribers")).toBeInTheDocument();
  expect(within(hero).getByText("Starts in 8h 25m")).toBeInTheDocument();
  expect(screen.getAllByRole("article")).toHaveLength(2);
  expect(screen.getByRole("tab", { name: /^Upcoming,\s?3$/ })).toHaveAttribute("aria-selected", "true");
  expect(screen.getByRole("tab", { name: /^Past sessions,\s?1$/ })).toBeInTheDocument();
});

test("the status badge is full soon or open", async () => {
  open();

  const cards = await screen.findAllByRole("article");
  expect(within(cards[0] as HTMLElement).getByText("Open")).toBeInTheDocument();
  expect(within(cards[1] as HTMLElement).getByText("Full")).toBeInTheDocument();
  expect(within(cards[1] as HTMLElement).getByText("of 10 players · 2 waiting", { exact: false })).toBeInTheDocument();
  expect(within(cards[1] as HTMLElement).getByRole("button", { name: "Join waitlist" })).toBeInTheDocument();
  expect(within((await screen.findByText("Next session · Today at 23:15")).closest(".hero") as HTMLElement).getByText("Starting soon")).toBeInTheDocument();
});

test("joining says so and undo leaves again", async () => {
  let joined = false;
  const api = open("/sessions", {
    "POST /api/sessions/g2/join": () => {
      joined = true;
      return jsonResponse({ status: "joined", position: null });
    },
    "DELETE /api/sessions/g2/join": () => {
      joined = false;
      return jsonResponse({ status: "left", position: null });
    },
  });

  const cards = await screen.findAllByRole("article");
  await userEvent.click(within(cards[0] as HTMLElement).getByRole("button", { name: "Join" }));

  expect(await screen.findByText("You joined the session")).toBeInTheDocument();
  // Review M7: hub users get no reminder (only Discord players are pinged), so the toast promises none.
  expect(screen.getByText("Minecraft · Tomorrow at 15:00. You are on the player list.")).toBeInTheDocument();
  expect(joined).toBe(true);
  await userEvent.click(screen.getByRole("button", { name: "Undo" }));
  await waitFor(() => expect(joined).toBe(false));
  expect(api.mock.calls.some(([u, i]) => String(u) === "/api/sessions/g2/join" && i?.method === "DELETE")).toBe(true);
});

test("a full session offers the waitlist and says the number", async () => {
  open("/sessions", { "POST /api/sessions/g3/join": () => jsonResponse({ status: "waitlisted", position: 3 }) });

  const cards = await screen.findAllByRole("article");
  await userEvent.click(within(cards[1] as HTMLElement).getByRole("button", { name: "Join waitlist" }));

  expect(await screen.findByText("Added to the waitlist")).toBeInTheDocument();
  // Review M7: hub users get no DM; the waitlist moves them up by itself.
  expect(screen.getByText("You are number 3 for 5v5 customs: Clubhouse vs Mods. You move up by yourself when a slot opens.")).toBeInTheDocument();
});

test("joined by me is empty with a way back", async () => {
  open("/sessions?tab=mine");

  expect(await screen.findByText("You have not joined any sessions yet")).toBeInTheDocument();
  expect(screen.getByText("Pick a session from Upcoming, or schedule your own and invite the Clubhouse.")).toBeInTheDocument();
  await userEvent.click(screen.getByRole("button", { name: "Browse sessions" }));
  expect(await screen.findByRole("tab", { name: /^Upcoming,\s?3$/ })).toHaveAttribute("aria-selected", "true");
});

test("past sessions show result and mvp", async () => {
  open("/sessions?tab=past");

  const row = (await screen.findByText("Operation: Snowball")).closest("tr") as HTMLElement;
  expect(within(row).getByText("Helldivers 2")).toBeInTheDocument();
  expect(within(row).getByText("Sun 22 Nov")).toBeInTheDocument();
  expect(within(row).getByText("4/4")).toBeInTheDocument();
  expect(within(row).getByText("3 of 4 missions cleared")).toBeInTheDocument();
  expect(within(row).getByText("kaasbaas")).toBeInTheDocument();
});

test("the session modal lists players open slots and the waitlist", async () => {
  open("/sessions?session=g1", {
    "GET /api/sessions/g1": () => jsonResponse(detail(UPCOMING[0] as SessionCard, { me: "joined", waitlist: [{ participantId: "w1", name: "ravenclaw88", position: 1 }] })),
  });

  const modal = await screen.findByRole("dialog", { name: "Viewer crew #12: after-stream run" });
  expect(within(modal).getByText("Saturday 28 November at 23:15 · PC · Squad 1")).toBeInTheDocument();
  expect(within(modal).getByText("Players · 2 of 4")).toBeInTheDocument();
  expect(within(modal).getByText("Host")).toBeInTheDocument();
  expect(within(modal).getAllByText("Open slot")).toHaveLength(2);
  expect(within(modal).getByText("ravenclaw88")).toBeInTheDocument();
  expect(within(modal).getByText("You're in")).toBeInTheDocument();
  expect(within(modal).getByRole("button", { name: "Copy invite" })).toBeInTheDocument();
});
