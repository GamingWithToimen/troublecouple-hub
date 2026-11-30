import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { AppRoutes } from "../../app/router";
import { SESSION, jsonResponse, renderWithProviders, signedIn } from "../../test/render";

beforeEach(() => {
  vi.useFakeTimers({ now: new Date("2026-11-28T13:50:00Z"), toFake: ["Date"] });
});

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

test("create event validates and announces itself", async () => {
  const api = signedIn({
    "GET /api/members": () => jsonResponse({ items: [], page: 1, totalPages: 1, total: 0, counts: { all: 0, mod: 0, vip: 0, sub: 0, follower: 0, banned: 0 } }),
    "GET /api/moderation/queue": () => jsonResponse([]),
    "GET /api/moderation/queue/count": () => jsonResponse({ count: 0 }),
    "GET /api/community/summary": () =>
      jsonResponse({ followers: { total: 1, thisMonth: 0 }, activeChatters: { total: 1, newThisMonth: 0 }, subscribers: { total: 1, thisMonth: 0 }, discord: { connected: true, members: 1, thisWeek: 0 } }),
    "GET /api/moderation/summary": () => jsonResponse({ timeouts: 0, bans: 0, automodHolds: 0 }),
    "GET /api/activity": () => jsonResponse([]),
    "GET /api/events": () => jsonResponse([]),
    "POST /api/events": (init) => {
      const body = JSON.parse(String(init?.body)) as { name: string; type: string };
      return jsonResponse({ id: "e1", name: body.name, type: body.type, startsAt: "2026-12-16T19:30:00Z", discordEventId: null }, 201);
    },
  });
  renderWithProviders(<AppRoutes />, { path: "/community", session: SESSION });

  await userEvent.click(await screen.findByRole("button", { name: "Create event" }));
  const modal = await screen.findByRole("dialog", { name: "Create community event" });
  await userEvent.click(within(modal).getByRole("button", { name: "Create event" }));
  expect(within(modal).getByText("Name the event")).toBeInTheDocument();

  await userEvent.type(within(modal).getByLabelText("Event name"), "Movie night");
  await userEvent.clear(within(modal).getByLabelText("Date"));
  await userEvent.type(within(modal).getByLabelText("Date"), "2026-11-27");
  await userEvent.click(within(modal).getByRole("button", { name: "Create event" }));
  expect(within(modal).getByText("Pick a time in the future")).toBeInTheDocument();
  expect(api).not.toHaveBeenCalledWith("/api/events", expect.objectContaining({ method: "POST" }));

  await userEvent.clear(within(modal).getByLabelText("Date"));
  await userEvent.type(within(modal).getByLabelText("Date"), "2026-12-16");
  await userEvent.clear(within(modal).getByLabelText("Time"));
  await userEvent.type(within(modal).getByLabelText("Time"), "20:30");
  await userEvent.click(within(modal).getByRole("button", { name: "Create event" }));
  await waitFor(() =>
    expect(api).toHaveBeenCalledWith(
      "/api/events",
      expect.objectContaining({ method: "POST", body: JSON.stringify({ name: "Movie night", type: "discord_event", date: "2026-12-16", time: "20:30" }) }),
    ),
  );
  expect(await screen.findByText("Event created")).toBeInTheDocument();
  expect(screen.getByText("Movie night · Wed 16 Dec at 20:30")).toBeInTheDocument();
  await waitFor(() => expect(screen.queryByRole("dialog", { name: "Create community event" })).not.toBeInTheDocument());
});
