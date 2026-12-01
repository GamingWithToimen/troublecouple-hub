import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { AppRoutes } from "../../app/router";
import { SESSION, jsonResponse, renderWithProviders, signedIn } from "../../test/render";
import type { SessionCard, SessionDetail } from "./api";

const card = (over: Partial<SessionCard> = {}): SessionCard => ({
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
  players: [{ name: "TroubleCouple", avatarUrl: null }, { name: "LunaByte", avatarUrl: null }],
  me: "joined",
  myPosition: null,
  result: null,
  mvp: null,
  ...over,
});

const detail = (c: SessionCard, over: Partial<SessionDetail> = {}): SessionDetail => ({
  ...c,
  etag: "7",
  playersAll: [
    { participantId: "p-host", name: "TroubleCouple", avatarUrl: null, host: true, me: true, source: "hub" },
    { participantId: "p-luna", name: "LunaByte", avatarUrl: null, host: false, me: false, source: "discord" },
  ],
  waitlist: [],
  discordUrl: null,
  ...over,
});

const CONNECTED = { ...SESSION, integrations: { twitch: "connected", discord: "connected" } };

beforeEach(() => {
  vi.useFakeTimers({ now: new Date("2026-11-28T13:50:00Z"), toFake: ["Date"] });
});

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

type Routes = Parameters<typeof signedIn>[0];

function open(path: string, extra: Routes = {}, lists: { upcoming?: SessionCard[]; past?: SessionCard[] } = {}, session: typeof SESSION = SESSION) {
  const api = signedIn({
    "GET /api/categories": () => jsonResponse([{ id: "c1", twitchId: "1", name: "Lethal Company", boxArtUrl: "" }]),
    ...extra,
  });
  const base = api.getMockImplementation();
  api.mockImplementation(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    if (url.startsWith("/api/sessions?tab=")) {
      const tab = url.split("tab=")[1];
      return jsonResponse(tab === "upcoming" ? (lists.upcoming ?? [card()]) : tab === "past" ? (lists.past ?? []) : []);
    }

    return (base as NonNullable<typeof base>)(input, init);
  });
  renderWithProviders(<AppRoutes />, { path, session });
  return api;
}

const call = (api: ReturnType<typeof signedIn>, method: string, path: string) =>
  api.mock.calls.find(([u, i]) => String(u) === path && (i?.method ?? "GET") === method);

const body = (api: ReturnType<typeof signedIn>, method: string, path: string) => {
  const c = call(api, method, path);
  return c ? JSON.parse(String(c[1]?.body)) : undefined;
};

test("schedule a session validates and announces where it was posted", async () => {
  const api = open(
    "/sessions?new=1",
    {
      "GET /api/discord/notifications": () =>
        jsonResponse({ sessionChannelId: "lfg", channels: [{ id: "lfg", name: "looking-for-group" }], roles: [] }),
      "GET /api/discord/channels": () =>
        jsonResponse([{ category: "Voice", voice: true, channels: [{ id: "v1", name: "Squad 1", type: "voice", messagesToday: 0, share: 0, inVoice: 0 }] }]),
      "POST /api/sessions": () =>
        jsonResponse(detail(card({ id: "g9", title: "Viewer crew #13", startsAt: "2026-11-30T20:00:00Z", maxPlayers: 5, audience: "everyone" })), 201),
    },
    {},
    CONNECTED,
  );

  const dialog = await screen.findByRole("dialog", { name: "Schedule a gaming session" });
  expect(await within(dialog).findByText("Invite your community to play. The session is posted in #looking-for-group.")).toBeInTheDocument();
  await userEvent.click(within(dialog).getByRole("button", { name: "Schedule session" }));
  expect(within(dialog).getByText("Add a title for the session")).toBeInTheDocument();
  expect(within(dialog).getByText("Choose a game")).toBeInTheDocument();
  expect(call(api, "POST", "/api/sessions")).toBeUndefined();

  await userEvent.click(within(dialog).getByRole("combobox", { name: "Category" }));
  await userEvent.click(await within(dialog).findByRole("option", { name: "Lethal Company" }));
  await userEvent.type(within(dialog).getByLabelText("Session title"), "Viewer crew #13");
  await userEvent.click(within(dialog).getByRole("button", { name: "More" }));
  await userEvent.selectOptions(await within(dialog).findByLabelText("Voice channel"), "Squad 1");
  await userEvent.click(within(dialog).getByRole("button", { name: "Schedule session" }));

  await waitFor(() => expect(body(api, "POST", "/api/sessions")).toBeDefined());
  expect(body(api, "POST", "/api/sessions")).toEqual({
    categoryId: "c1",
    title: "Viewer crew #13",
    date: "2026-11-30",
    time: "21:00",
    platform: "pc",
    maxPlayers: 5,
    voiceChannelId: "v1",
    audience: "everyone",
    notes: "",
    addMe: true,
  });
  expect(await screen.findByText("Session scheduled")).toBeInTheDocument();
  expect(screen.getByText("Lethal Company · Mon 30 Nov at 21:00 · posted in #looking-for-group")).toBeInTheDocument();
  await waitFor(() => expect(screen.queryByRole("dialog", { name: "Schedule a gaming session" })).not.toBeInTheDocument());
});

test("without discord the voice channel is disabled and the toast says so", async () => {
  open("/sessions?new=1", {
    "POST /api/sessions": () => jsonResponse(detail(card({ id: "g9", title: "Viewer crew #13", startsAt: "2026-11-30T20:00:00Z" })), 201),
  });

  const dialog = await screen.findByRole("dialog", { name: "Schedule a gaming session" });
  const voice = within(dialog).getByLabelText("Voice channel");
  expect(voice).toBeDisabled();
  expect(within(voice).getByRole("option", { name: "Connect Discord to pick a voice channel" })).toBeInTheDocument();
  await userEvent.click(within(dialog).getByRole("combobox", { name: "Category" }));
  await userEvent.click(await within(dialog).findByRole("option", { name: "Lethal Company" }));
  await userEvent.type(within(dialog).getByLabelText("Session title"), "Viewer crew #13");
  await userEvent.click(within(dialog).getByRole("button", { name: "Schedule session" }));

  expect(await screen.findByText("Lethal Company · Mon 30 Nov at 21:00 · Discord is not connected")).toBeInTheDocument();
});

test("edit keeps the values and saves with the etag", async () => {
  const api = open("/sessions?edit=1&session=g1", {
    "GET /api/sessions/g1": () => jsonResponse(detail(card())),
    "PUT /api/sessions/g1": () => jsonResponse(detail(card({ title: "Viewer crew #12: the rematch" }), { etag: "8" })),
  });

  const dialog = await screen.findByRole("dialog", { name: "Edit session" });
  expect(within(dialog).getByLabelText("Session title")).toHaveValue("Viewer crew #12: after-stream run");
  expect(within(dialog).getByLabelText("Date")).toHaveValue("2026-11-28");
  expect(within(dialog).getByLabelText("Start time")).toHaveValue("23:15");
  expect(within(dialog).queryByRole("switch", { name: "Add me as a player" })).not.toBeInTheDocument();
  await userEvent.clear(within(dialog).getByLabelText("Session title"));
  await userEvent.type(within(dialog).getByLabelText("Session title"), "Viewer crew #12: the rematch");
  await userEvent.click(within(dialog).getByRole("button", { name: "Save changes" }));

  await waitFor(() => expect(call(api, "PUT", "/api/sessions/g1")).toBeDefined());
  expect(new Headers(call(api, "PUT", "/api/sessions/g1")?.[1]?.headers).get("If-Match")).toBe('"7"');
  expect(body(api, "PUT", "/api/sessions/g1")).toEqual({
    categoryId: "c1",
    title: "Viewer crew #12: the rematch",
    date: "2026-11-28",
    time: "23:15",
    platform: "pc",
    maxPlayers: 4,
    voiceChannelId: "v1",
    audience: "subscribers",
    notes: "Quick three-moon run after tonight's stream.",
  });
  expect(await screen.findByText("Session saved")).toBeInTheDocument();
});

test("a server field error shows under its field", async () => {
  open("/sessions?edit=1&session=g1", {
    "GET /api/sessions/g1": () => jsonResponse(detail(card())),
    "PUT /api/sessions/g1": () =>
      jsonResponse({ status: 400, title: "Check the form", errors: { maxPlayers: ["2 players already joined. Keep at least 2 slots."] } }, 400),
  });

  const dialog = await screen.findByRole("dialog", { name: "Edit session" });
  await userEvent.click(within(dialog).getByRole("button", { name: "Save changes" }));
  expect(await within(dialog).findByText("2 players already joined. Keep at least 2 slots.")).toBeInTheDocument();
});

test("cancel asks once more", async () => {
  const api = open("/sessions?edit=1&session=g1", {
    "GET /api/sessions/g1": () => jsonResponse(detail(card())),
    "POST /api/sessions/g1/cancel": () => jsonResponse(detail(card({ status: "cancelled" }))),
  });

  const dialog = await screen.findByRole("dialog", { name: "Edit session" });
  await userEvent.click(within(dialog).getByRole("button", { name: "Cancel session" }));
  expect(call(api, "POST", "/api/sessions/g1/cancel")).toBeUndefined();
  await userEvent.click(within(dialog).getByRole("button", { name: "Click again to cancel" }));

  await waitFor(() => expect(call(api, "POST", "/api/sessions/g1/cancel")).toBeDefined());
  expect(await screen.findByText("Session cancelled")).toBeInTheDocument();
  await waitFor(() => expect(screen.queryByRole("dialog", { name: "Edit session" })).not.toBeInTheDocument());
});

test("the session modal offers edit to the host", async () => {
  open("/sessions?session=g1", { "GET /api/sessions/g1": () => jsonResponse(detail(card())) });

  const dialog = await screen.findByRole("dialog", { name: "Viewer crew #12: after-stream run" });
  await userEvent.click(within(dialog).getByRole("button", { name: "Edit" }));
  expect(await screen.findByRole("dialog", { name: "Edit session" })).toBeInTheDocument();
});

test("add result picks an mvp from the players", async () => {
  const played = card({ id: "p1", title: "Operation: Snowball", startsAt: "2026-11-22T14:00:00Z", status: "scheduled", me: "joined" });
  const api = open(
    "/sessions?tab=past",
    {
      "GET /api/sessions/p1": () => jsonResponse(detail(played)),
      "PUT /api/sessions/p1/result": () => jsonResponse(detail({ ...played, status: "completed", result: "3 of 4 missions cleared", mvp: { name: "LunaByte" } })),
    },
    { past: [played] },
  );

  await userEvent.click(await screen.findByRole("button", { name: "Add result" }));
  const dialog = await screen.findByRole("dialog", { name: "Add result" });
  const mvp = await within(dialog).findByLabelText("MVP");
  expect(within(mvp).getAllByRole("option").map((o) => o.textContent)).toEqual(["No MVP", "TroubleCouple", "LunaByte"]);
  await userEvent.type(within(dialog).getByLabelText("Result"), "3 of 4 missions cleared");
  await userEvent.selectOptions(mvp, "LunaByte");
  await userEvent.click(within(dialog).getByRole("button", { name: "Save result" }));

  await waitFor(() => expect(body(api, "PUT", "/api/sessions/p1/result")).toEqual({ result: "3 of 4 missions cleared", mvpParticipantId: "p-luna" }));
  expect(await screen.findByText("Result saved")).toBeInTheDocument();
});

test("the create menu and overview open the form", async () => {
  open("/sessions");
  const [create] = await screen.findAllByRole("button", { name: "Create" });
  if (!create) throw new Error("no Create button");
  await userEvent.click(create);
  await userEvent.click(await screen.findByRole("menuitem", { name: /Plan a gaming session/ }));
  expect(await screen.findByRole("dialog", { name: "Schedule a gaming session" })).toBeInTheDocument();
});

test("the overview quick action opens the form", async () => {
  open("/");
  expect(await screen.findByRole("link", { name: /Plan a session/ })).toHaveAttribute("href", "/sessions?new=1");
});

test("a server error for the start shows under the date", async () => {
  open(
    "/sessions?edit=1&session=g1",
    {
      "GET /api/sessions/g1": () => jsonResponse(detail(card())),
      "PUT /api/sessions/g1": () => jsonResponse({ status: 400, title: "Check the form", errors: { startsAt: ["Pick a future date"] } }, 400),
    },
  );
  const dialog = await screen.findByRole("dialog", { name: "Edit session" });
  await userEvent.click(within(dialog).getByRole("button", { name: "Save changes" }));
  expect(await within(dialog).findByText("Pick a future date")).toBeInTheDocument();
});

test("a refused mvp shows under the mvp field", async () => {
  const played = card({ id: "p1", title: "Operation: Snowball", startsAt: "2026-11-22T14:00:00Z" });
  open(
    "/sessions?tab=past&result=p1",
    {
      "GET /api/sessions/p1": () => jsonResponse(detail(played)),
      "PUT /api/sessions/p1/result": () => jsonResponse({ status: 400, title: "Check the form", errors: { mvp: ["Pick one of the players"] } }, 400),
    },
    { past: [played] },
  );
  const dialog = await screen.findByRole("dialog", { name: "Add result" });
  await userEvent.click(await within(dialog).findByRole("button", { name: "Save result" }));
  expect(await within(dialog).findByText("Pick one of the players")).toBeInTheDocument();
});
