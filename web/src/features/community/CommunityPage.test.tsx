import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { AppRoutes } from "../../app/router";
import { SESSION, jsonResponse, renderWithProviders, signedIn } from "../../test/render";
import type { MemberPage, MemberRow, QueueItem } from "./api";

const member = (over: Partial<MemberRow>): MemberRow => ({
  id: "m1",
  name: "pixelpanda_",
  role: "sub",
  since: "2025-03-01T00:00:00Z",
  watchHours: 412,
  chatMessages: 1830,
  lastSeenAt: "2026-11-28T13:38:00Z",
  online: false,
  discord: true,
  ...over,
});

const page = (items: MemberRow[], over: Partial<MemberPage> = {}): MemberPage => ({
  items,
  page: 1,
  totalPages: 1,
  total: items.length,
  counts: { all: 6, mod: 1, vip: 1, sub: 2, follower: 1, banned: 1 },
  ...over,
});

const QUEUE: QueueItem[] = [
  { id: "q1", author: "toxic_tony99", text: "[blocked link] free followers here", reason: "Spam link", heldAt: "2026-11-28T13:49:00Z", memberId: null },
  { id: "q2", author: "anon_4421", text: "you are both trash at this game lol", reason: "Harassment, level 2", heldAt: "2026-11-28T13:49:30Z", memberId: null },
];

beforeEach(() => {
  vi.useFakeTimers({ now: new Date("2026-11-28T13:50:00Z"), toFake: ["Date"] });
});

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

function open(path = "/community", extra: Parameters<typeof signedIn>[0] = {}, queue: QueueItem[] = QUEUE) {
  let items = queue;
  const api = signedIn({
    "GET /api/members": () => jsonResponse(page([member({}), member({ id: "m2", name: "nightowl", role: "follower", online: true, discord: false })])),
    "GET /api/moderation/queue": () => jsonResponse(items),
    "GET /api/moderation/queue/count": () => jsonResponse({ count: items.length }),
    "GET /api/community/summary": () =>
      jsonResponse({ followers: { total: 8412, thisMonth: 312 }, activeChatters: { total: 1206, newThisMonth: 40 }, subscribers: { total: 146, thisMonth: 9 }, discord: { connected: true, members: 3184, thisWeek: 41 } }),
    "GET /api/moderation/summary": () => jsonResponse({ timeouts: 14, bans: 2, automodHolds: 37 }),
    "GET /api/activity": () => jsonResponse([{ id: "a1", type: "follow", actor: "BramBraadworst", text: "BramBraadworst followed", at: "2026-11-28T13:38:00Z" }]),
    "GET /api/events": () => jsonResponse([{ id: "e1", name: "Movie night", type: "discord_event", startsAt: "2026-12-16T19:30:00Z", discordEventId: "5555" }]),
    "POST /api/moderation/queue/q1/allow": () => {
      items = items.filter((i) => i.id !== "q1");
      return jsonResponse({ status: "allowed" });
    },
    ...extra,
  });
  renderWithProviders(<AppRoutes />, { path, session: SESSION });
  return api;
}

const memberCalls = (api: ReturnType<typeof open>) => api.mock.calls.map(([url]) => String(url)).filter((u) => u === "/api/members" || u.startsWith("/api/members?"));

test("filters live in the URL and the table follows them", async () => {
  const user = userEvent.setup();
  const api = open("/community?role=vip&q=panda");

  expect(await screen.findByText("pixelpanda_")).toBeInTheDocument();
  expect(memberCalls(api)).toContain("/api/members?q=panda&role=vip");
  expect(screen.getByRole("button", { name: "VIPs" })).toHaveAttribute("aria-pressed", "true");
  expect(screen.getByText("Online")).toBeInTheDocument();
  expect(screen.getAllByText("Mar 2025")).toHaveLength(2);

  await user.click(screen.getByRole("button", { name: "Mods" }));
  await waitFor(() => expect(memberCalls(api)).toContain("/api/members?q=panda&role=mod"));

  await user.clear(screen.getByRole("searchbox", { name: "Find a member" }));
  await user.type(screen.getByRole("searchbox", { name: "Find a member" }), "owl");
  await waitFor(() => expect(memberCalls(api)).toContain("/api/members?q=owl&role=mod"));
});

test("an empty search explains itself", async () => {
  open("/community?q=zzz", { "GET /api/members": () => jsonResponse(page([], { total: 0 })) });

  expect(await screen.findByText("No members found")).toBeInTheDocument();
  expect(screen.getByText('Nobody called "zzz" in this group. Check the spelling or switch to All.')).toBeInTheDocument();
});

test("a twitch viewer who does not follow is labelled Viewer", async () => {
  open("/community", { "GET /api/members": () => jsonResponse(page([member({ id: "m9", name: "lurker_lou", role: "viewer" })])) });
  const row = (await screen.findByText("lurker_lou")).closest("tr") as HTMLElement;
  expect(within(row).getByText("Viewer")).toBeInTheDocument();
});

test("allowing a held message removes it and says so", async () => {
  const user = userEvent.setup();
  const api = open();

  const queue = await screen.findByRole("region", { name: "Moderation" });
  await user.click((await within(queue).findAllByRole("button", { name: "Allow message" }))[0] as HTMLElement);

  expect(await screen.findByText("Message allowed")).toBeInTheDocument();
  expect(screen.getByText("toxic_tony99's message is now visible in chat.")).toBeInTheDocument();
  await waitFor(() => expect(within(queue).queryByText("toxic_tony99")).not.toBeInTheDocument());
  expect(api.mock.calls.some(([u, init]) => String(u) === "/api/moderation/queue/q1/allow" && init?.method === "POST")).toBe(true);
});

test("a hold another moderator already allowed says so instead of claiming a timeout", async () => {
  const user = userEvent.setup();
  open("/community", { "POST /api/moderation/queue/q1/deny": () => jsonResponse({ status: "allowed" }) });

  const queue = await screen.findByRole("region", { name: "Moderation" });
  await user.click((await within(queue).findAllByRole("button", { name: "Deny message" }))[0] as HTMLElement);

  expect(await screen.findByText("Already allowed")).toBeInTheDocument();
  expect(screen.getByText("Someone else already allowed toxic_tony99's message.")).toBeInTheDocument();
  expect(screen.queryByText("Message denied")).not.toBeInTheDocument();
});

test("an expired hold shows why", async () => {
  const user = userEvent.setup();
  open("/community", {
    "POST /api/moderation/queue/q1/deny": () =>
      jsonResponse({ status: 409, title: "This message expired on Twitch. Twitch only holds messages for a few minutes." }, 409),
  });

  const queue = await screen.findByRole("region", { name: "Moderation" });
  await user.click((await within(queue).findAllByRole("button", { name: "Deny message" }))[0] as HTMLElement);

  expect(await screen.findByText("This message expired on Twitch. Twitch only holds messages for a few minutes.")).toBeInTheDocument();
});

test("the queue shows clear when empty", async () => {
  open("/community", {}, []);

  expect(await screen.findByText("Queue is clear")).toBeInTheDocument();
  expect(screen.getByText("Nice. AutoMod will hold new messages here.")).toBeInTheDocument();
});

test("export downloads the current filter", async () => {
  open("/community?role=vip&q=panda");

  const link = await screen.findByRole("link", { name: "Export list" });
  expect(link).toHaveAttribute("href", "/api/members/export?q=panda&role=vip");
  expect(link).toHaveAttribute("download");
});

test("the nav badge counts held messages", async () => {
  open("/");

  // The sidebar badge and the Overview's "Held messages" quick action.
  expect(await screen.findAllByLabelText("2 held messages to review")).toHaveLength(2);
});

test("kpis, activity and events follow the prototype", async () => {
  open();

  expect(await screen.findByText("8,412")).toBeInTheDocument();
  expect(screen.getByText("+312 this month")).toBeInTheDocument();
  expect(screen.getByText("+41 this week")).toBeInTheDocument();
  expect(await screen.findByText("BramBraadworst")).toBeInTheDocument();
  expect(screen.getByText("Live feed")).toBeInTheDocument();
  expect(await screen.findByText("Movie night")).toBeInTheDocument();
  expect(screen.getByText("Discord event")).toBeInTheDocument();
});

test("an expired hold disappears without a reload", async () => {
  open("/community", {}, [
    { id: "old", author: "late_larry", text: "too late", reason: "Spam link", heldAt: "2026-11-28T13:44:00Z", memberId: null },
    { id: "new", author: "fresh_fran", text: "just now", reason: "Spam link", heldAt: "2026-11-28T13:49:00Z", memberId: null },
  ]);

  const queue = await screen.findByRole("region", { name: "Moderation" });
  expect(await within(queue).findByText("fresh_fran")).toBeInTheDocument();
  expect(within(queue).queryByText("late_larry")).not.toBeInTheDocument();
});

test("an empty segment without a search explains itself", async () => {
  open("/community?role=vip", { "GET /api/members": () => jsonResponse(page([])) });

  expect(await screen.findByText("No VIPs yet")).toBeInTheDocument();
  expect(screen.getByText("People show up here as they follow, subscribe or join the Discord.")).toBeInTheDocument();
});

test("a moderator without community does not ask for the queue count", async () => {
  const api = signedIn({ "GET /api/auth/session": () => jsonResponse({ ...SESSION, user: { ...SESSION.user, teamRole: "moderator" }, permissions: ["clips.read"] }) });
  renderWithProviders(<AppRoutes />, { path: "/", session: { ...SESSION, user: { ...SESSION.user, teamRole: "moderator" }, permissions: ["clips.read"] } });

  await waitFor(() => expect(api.mock.calls.some(([u]) => String(u).startsWith("/api/clips/to-review"))).toBe(true));
  expect(api.mock.calls.some(([u]) => String(u).startsWith("/api/moderation/queue/count"))).toBe(false);
});
