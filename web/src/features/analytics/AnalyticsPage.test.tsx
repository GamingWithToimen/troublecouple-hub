import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { AppRoutes } from "../../app/router";
import { SESSION, jsonResponse, renderWithProviders, signedIn } from "../../test/render";

afterEach(() => vi.unstubAllGlobals());

const period = (avg: number, peak: number, followers: number, hours: number, streams: number) => ({ avgViewers: avg, peakViewers: peak, followersGained: followers, hoursStreamed: hours, streams });

const FULL = {
  "GET /api/analytics/summary": () =>
    jsonResponse({ current: period(150, 300, 30, 5, 2), previous: period(100, 200, 20, 4, 2), sparklines: { avgViewers: [100, 200], peakViewers: [150, 300], followersGained: [10, 20], minutesStreamed: [120, 180] } }),
  "GET /api/analytics/streams": () =>
    jsonResponse([
      { label: "24 Nov", tooltip: "B · Tue 24 Nov", avg: 100, peak: 150, followers: 10, streamId: "b" },
      { label: "26 Nov", tooltip: "A · Thu 26 Nov", avg: 200, peak: 300, followers: 20, streamId: "a" },
    ]),
  "GET /api/analytics/retention": () => jsonResponse({ streamTitle: "Nightmare difficulty", minutes: [0, 15, 30, 45, 60, 75, 90, 105, 120], last: [100, 90, 80, 75, 70, 66, 64, 63, 61], average: [100, 80, 70, 63, 59, 56, 54, 52, 50] }),
  "GET /api/analytics/categories": () =>
    jsonResponse([
      { game: "Lethal Company", hours: 4, avgViewers: 220 },
      { game: "Phasmophobia", hours: 1, avgViewers: 300 },
    ]),
  "GET /api/analytics/growth": () =>
    jsonResponse([
      { month: "2026-10", followers: 1100, discordMembers: null },
      { month: "2026-11", followers: 1212, discordMembers: null },
    ]),
  "GET /api/analytics/best-streams": () => jsonResponse([{ streamId: "a", title: "Nightmare difficulty", category: "Phasmophobia", startsAt: "2026-11-26T19:00:00Z", avg: 212, peak: 388, durationMin: 195, followers: 41 }]),
  "GET /api/analytics/audience-heatmap": () =>
    jsonResponse(["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"].flatMap((day) => [16, 17, 18, 19, 20, 21, 22, 23].map((hour) => ({ day, hour, value: day === "Sun" && hour === 20 ? 1 : null, avgViewers: day === "Sun" && hour === 20 ? 240 : null })))),
};

test("shows the range with deltas, the cards in the prototype's order and D9's replacements", async () => {
  signedIn(FULL);
  renderWithProviders(<AppRoutes />, { path: "/analytics", session: SESSION });

  expect(await screen.findByText("Average viewers up 50% over the last 30 days")).toBeInTheDocument();
  expect(screen.getByText("150")).toBeInTheDocument();
  expect(screen.getAllByText("▲ 50%")).toHaveLength(3); // average, peak and followers
  expect(screen.getByText("▲ 25%")).toBeInTheDocument(); // hours
  expect(screen.queryByText(/Avg watch time/)).not.toBeInTheDocument();
  expect(await screen.findByText("61% of the peak audience is still there after two hours")).toBeInTheDocument();
  expect(screen.getByText("Phasmophobia draws the biggest crowd")).toBeInTheDocument();
  expect(screen.getByText("Your best start time: Sun 20:00")).toBeInTheDocument();
  const table = screen.getByRole("table");
  expect(within(table).getByText("Nightmare difficulty")).toBeInTheDocument();
  expect(within(table).getByText("+41")).toBeInTheDocument();
});

test("switching the range asks for that range", async () => {
  const api = signedIn(FULL);
  renderWithProviders(<AppRoutes />, { path: "/analytics", session: SESSION });
  await screen.findByText("Average viewers up 50% over the last 30 days");

  await userEvent.click(screen.getByRole("button", { name: "7 days" }));

  await waitFor(() => expect(api.mock.calls.some(([url]) => String(url) === "/api/analytics/summary?range=7d")).toBe(true));
  expect(screen.getByRole("button", { name: "7 days" })).toHaveAttribute("aria-pressed", "true");
});

test("with no measured streams every card explains why it is empty", async () => {
  signedIn({
    "GET /api/analytics/summary": () => jsonResponse({ current: period(0, 0, 0, 0, 0), previous: period(0, 0, 0, 0, 0), sparklines: { avgViewers: [], peakViewers: [], followersGained: [], minutesStreamed: [] } }),
    "GET /api/analytics/streams": () => jsonResponse([]),
    "GET /api/analytics/retention": () => jsonResponse({ streamTitle: null, minutes: [], last: [], average: [] }),
    "GET /api/analytics/categories": () => jsonResponse([]),
    "GET /api/analytics/growth": () => jsonResponse([]),
    "GET /api/analytics/best-streams": () => jsonResponse([]),
    "GET /api/analytics/audience-heatmap": () => jsonResponse([]),
  });
  renderWithProviders(<AppRoutes />, { path: "/analytics", session: SESSION });

  expect(await screen.findByText("No streams with viewer data in this period")).toBeInTheDocument();
  expect(screen.getByText("No minute-by-minute data yet")).toBeInTheDocument();
  expect(screen.getByText("Growth starts with the daily snapshots")).toBeInTheDocument();
  expect(screen.queryByText(/NaN/)).not.toBeInTheDocument();
});

test("Copy CSV copies the server's export", async () => {
  const writeText = vi.fn(async () => undefined);
  Object.defineProperty(navigator, "clipboard", { value: { writeText }, configurable: true });
  signedIn({ ...FULL, "GET /api/analytics/export": () => new Response("Date,Start\n2026-11-26,20:00\n", { status: 200, headers: { "Content-Type": "text/csv" } }) });
  renderWithProviders(<AppRoutes />, { path: "/analytics", session: SESSION });

  await userEvent.click(await screen.findByRole("button", { name: "Copy CSV" }));

  await waitFor(() => expect(writeText).toHaveBeenCalledWith("Date,Start\n2026-11-26,20:00\n"));
  expect(await screen.findByText("CSV copied")).toBeInTheDocument();
});
