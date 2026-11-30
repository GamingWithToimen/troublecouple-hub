import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { AppRoutes } from "../../app/router";
import { SESSION, jsonResponse, renderWithProviders, signedIn } from "../../test/render";
import type { MemberDetail, MemberPage } from "./api";

const DETAIL: MemberDetail = {
  id: "m1",
  name: "pixelpanda_",
  role: "sub",
  since: "2025-03-01T00:00:00Z",
  watchHours: 412,
  chatMessages: 1830,
  lastSeenAt: "2026-11-28T11:50:00Z",
  online: false,
  discord: false,
  subMonths: 14,
  twitchLogin: "pixelpanda_",
  discordUsername: null,
  linked: false,
  activity: [{ type: "subscribe", text: "pixelpanda_ subscribed", at: "2026-11-27T20:00:00Z" }],
  notes: [{ id: "n1", author: "Toimen", body: "Always kind in chat", at: "2026-11-20T19:00:00Z" }],
};

const PAGE: MemberPage = {
  items: [{ ...DETAIL }],
  page: 1,
  totalPages: 1,
  total: 1,
  counts: { all: 1, mod: 0, vip: 0, sub: 1, follower: 0, banned: 0 },
};

beforeEach(() => {
  vi.useFakeTimers({ now: new Date("2026-11-28T13:50:00Z"), toFake: ["Date"] });
});

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

function open(extra: Parameters<typeof signedIn>[0] = {}, detail: MemberDetail = DETAIL) {
  const api = signedIn({
    "GET /api/members": () => jsonResponse(PAGE),
    "GET /api/members/m1": () => jsonResponse(detail),
    "GET /api/moderation/queue": () => jsonResponse([]),
    "GET /api/moderation/queue/count": () => jsonResponse({ count: 0 }),
    "GET /api/community/summary": () =>
      jsonResponse({ followers: { total: 1, thisMonth: 0 }, activeChatters: { total: 1, newThisMonth: 0 }, subscribers: { total: 1, thisMonth: 0 }, discord: { connected: true, members: 1, thisWeek: 0 } }),
    "GET /api/moderation/summary": () => jsonResponse({ timeouts: 0, bans: 0, automodHolds: 0 }),
    "GET /api/activity": () => jsonResponse([]),
    "GET /api/events": () => jsonResponse([]),
    ...extra,
  });
  renderWithProviders(<AppRoutes />, { path: "/community?member=m1", session: SESSION });
  return api;
}

const drawer = async () => screen.findByRole("dialog", { name: "pixelpanda_" });

test("the drawer shows the member's stats activity and notes", async () => {
  open();
  const d = await drawer();
  expect(within(d).getByText("14 months subbed")).toBeInTheDocument();
  expect(within(d).getByText("Watch hours").nextSibling).toHaveTextContent("412");
  expect(within(d).getByText("Chat messages").nextSibling).toHaveTextContent("1,830");
  expect(within(d).getByText("Following since").nextSibling).toHaveTextContent("Mar 2025");
  expect(within(d).getByText("Last seen").nextSibling).toHaveTextContent("2h ago");
  expect(within(d).getByText("pixelpanda_ subscribed")).toBeInTheDocument();
  expect(within(d).getByText("Always kind in chat")).toBeInTheDocument();
  expect(within(d).getByRole("button", { name: "Give VIP" })).toBeInTheDocument();
  expect(within(d).getByRole("button", { name: "Link Discord" })).toBeInTheDocument();

  await userEvent.keyboard("{Escape}");
  await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
  expect(document.activeElement).toHaveAttribute("data-member", "m1");
});

test("a note is saved", async () => {
  const api = open({ "POST /api/members/m1/notes": () => jsonResponse({ id: "n2" }, 201) });
  const d = await drawer();
  await userEvent.type(within(d).getByLabelText("Private mod note"), "Asked about the giveaway{Enter}");
  await waitFor(() => expect(api).toHaveBeenCalledWith("/api/members/m1/notes", expect.objectContaining({ method: "POST", body: JSON.stringify({ body: "Asked about the giveaway" }) })));
  await waitFor(() => expect(within(d).getByLabelText("Private mod note")).toHaveValue(""));
});

test("ban needs a reason and confirms", async () => {
  const api = open({ "POST /api/members/m1/ban": () => jsonResponse({ member: { ...DETAIL, role: "banned" }, discord: false }) });
  const d = await drawer();
  await userEvent.click(within(d).getByRole("button", { name: "Ban" }));
  const confirm = await screen.findByRole("dialog", { name: "Ban pixelpanda_?" });
  await userEvent.click(within(confirm).getByRole("button", { name: "Ban" }));
  expect(within(confirm).getByText("Give a reason for the ban")).toBeInTheDocument();
  expect(api).not.toHaveBeenCalledWith("/api/members/m1/ban", expect.anything());

  await userEvent.type(within(confirm).getByLabelText("Reason"), "Spam");
  await userEvent.click(within(confirm).getByRole("button", { name: "Ban" }));
  await waitFor(() => expect(api).toHaveBeenCalledWith("/api/members/m1/ban", expect.objectContaining({ method: "POST", body: JSON.stringify({ reason: "Spam" }) })));
  expect(await screen.findByText("pixelpanda_ is banned")).toBeInTheDocument();
  await waitFor(() => expect(screen.queryByRole("dialog", { name: "Ban pixelpanda_?" })).not.toBeInTheDocument());
});

test("timeout says where it was applied", async () => {
  open({ "POST /api/members/m1/timeout": () => jsonResponse({ member: DETAIL, discord: false }) });
  const d = await drawer();
  await userEvent.click(within(d).getByRole("button", { name: "Timeout" }));
  expect(await screen.findByText("pixelpanda_ timed out for 10 minutes")).toBeInTheDocument();
  expect(screen.getByText("Applied on Twitch.")).toBeInTheDocument();
});

test("vip on a linked member mentions the Discord role", async () => {
  open({ "POST /api/members/m1/vip": () => jsonResponse({ member: { ...DETAIL, role: "vip" }, discord: true }) }, { ...DETAIL, linked: true, discord: true, discordUsername: "panda" });
  const d = await drawer();
  await userEvent.click(within(d).getByRole("button", { name: "Give VIP" }));
  expect(await screen.findByText("pixelpanda_ is now a VIP")).toBeInTheDocument();
  expect(screen.getByText("They get the VIP badge on Twitch and the VIP role on Discord.")).toBeInTheDocument();
});

test("linking picks a discord member", async () => {
  const api = open({
    "GET /api/members/discord": () => jsonResponse([{ id: "d9", name: "panda#0001", joinedAt: "2025-01-01T00:00:00Z" }]),
    "POST /api/members/m1/link": () => jsonResponse({ member: { ...DETAIL, linked: true, discord: true, discordUsername: "panda#0001" }, discord: true }),
  });
  const d = await drawer();
  await userEvent.click(within(d).getByRole("button", { name: "Link Discord" }));
  const picker = await screen.findByRole("dialog", { name: "Link pixelpanda_ to Discord" });
  await userEvent.type(within(picker).getByLabelText("Find a Discord member"), "pan");
  await userEvent.click(await within(picker).findByRole("button", { name: /panda#0001/ }));
  await waitFor(() => expect(api).toHaveBeenCalledWith("/api/members/m1/link", expect.objectContaining({ method: "POST", body: JSON.stringify({ discordMemberId: "d9" }) })));
  expect(await screen.findByText("pixelpanda_ is linked to panda#0001")).toBeInTheDocument();
});

test("a discord-only member can be moderated and the toast says it goes to Discord", async () => {
  const discordOnly: MemberDetail = { ...DETAIL, role: "discord", twitchLogin: null, discordUsername: "pixelpanda_", discord: true, subMonths: 0 };
  const api = open({ "POST /api/members/m1/timeout": () => jsonResponse({ member: discordOnly, discord: true }) }, discordOnly);
  const d = await drawer();
  expect(within(d).queryByRole("button", { name: "Link Discord" })).not.toBeInTheDocument();
  await userEvent.click(within(d).getByRole("button", { name: "Timeout" }));
  await waitFor(() => expect(api).toHaveBeenCalledWith("/api/members/m1/timeout", expect.objectContaining({ method: "POST" })));
  expect(await screen.findByText("pixelpanda_ timed out for 10 minutes")).toBeInTheDocument();
  expect(screen.getByText("Sent to Discord.")).toBeInTheDocument();
});

test("a typed note is saved when the drawer closes", async () => {
  const api = open({ "POST /api/members/m1/notes": () => jsonResponse({ id: "n2" }, 201) });
  const d = await drawer();
  await userEvent.type(within(d).getByLabelText("Private mod note"), "Left mid-sentence");
  await userEvent.keyboard("{Escape}");
  await waitFor(() => expect(api).toHaveBeenCalledWith("/api/members/m1/notes", expect.objectContaining({ method: "POST", body: JSON.stringify({ body: "Left mid-sentence" }) })));
});
