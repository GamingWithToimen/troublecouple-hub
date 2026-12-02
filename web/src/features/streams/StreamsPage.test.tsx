import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { AppRoutes } from "../../app/router";
import { SESSION, jsonResponse, renderWithProviders, signedIn } from "../../test/render";
import type { Stream } from "./api";

const CATEGORY = { id: "c1", twitchId: "1234", name: "Lethal Company", boxArtUrl: "" };

const stream = (over: Partial<Stream>): Stream => ({
  id: "s1",
  title: "Lethal Company with chat",
  category: CATEGORY,
  startsAt: "2026-12-03T19:00:00Z",
  date: "2026-12-03",
  time: "20:00",
  durationMin: 180,
  status: "scheduled",
  description: "Quota or bust",
  tags: ["English", "Co-op", "Horror"],
  postDiscordAlert: true,
  cancelReason: null,
  syncStatus: "synced",
  syncError: null,
  stats: null,
  etag: "41",
  ...over,
});

const SCHEDULED = stream({});
const DRAFT = stream({ id: "s2", title: "Phasmophobia scares", startsAt: "2026-12-01T19:00:00Z", date: "2026-12-01", status: "draft", syncStatus: "not_synced" });
const CANCELLED = stream({ id: "s3", title: "Cancelled night", startsAt: "2026-11-30T19:00:00Z", date: "2026-11-30", status: "cancelled", cancelReason: "Both down with the flu" });

beforeEach(() => {
  vi.useFakeTimers({ now: new Date("2026-11-28T13:50:00Z"), toFake: ["Date"] });
});

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

function open(path = "/streams", extra: Parameters<typeof signedIn>[0] = {}, streams: Stream[] = [SCHEDULED, DRAFT, CANCELLED]) {
  const api = signedIn({
    "GET /api/streams": () => jsonResponse({ streams, sessions: [] }),
    "GET /api/streams/upcoming": () => jsonResponse(streams.filter((s) => s.status === "draft" || s.status === "scheduled").sort((a, b) => a.startsAt.localeCompare(b.startsAt))),
    "GET /api/categories": () => jsonResponse([CATEGORY]),
    ...extra,
  });
  renderWithProviders(<AppRoutes />, { path, session: SESSION });
  return api;
}

const body = (api: ReturnType<typeof open>, method: string, path: string) => {
  const call = api.mock.calls.find(([url, init]) => String(url).startsWith(path) && init?.method === method);
  return call ? (JSON.parse(String(call[1]?.body ?? "null")) as Record<string, unknown>) : undefined;
};

test("the calendar shows the month with chips by status and moves between months", async () => {
  open();

  expect(await screen.findByRole("heading", { name: "November 2026" })).toBeInTheDocument();
  const [chip] = await screen.findAllByTitle("Lethal Company with chat");
  expect(chip).toHaveClass("ev", "scheduled");
  expect(chip).toHaveTextContent("20:00Lethal Company");
  expect(screen.getAllByTitle("Phasmophobia scares")[0]).toHaveClass("ev", "draft");

  await userEvent.click(screen.getByRole("button", { name: "Next month" }));
  expect(await screen.findByRole("heading", { name: "December 2026" })).toBeInTheDocument();
  await userEvent.click(screen.getByRole("button", { name: "Today" }));
  expect(await screen.findByRole("heading", { name: "November 2026" })).toBeInTheDocument();
});

test("the calendar shows sessions as links", async () => {
  open("/streams", {
    "GET /api/streams": () =>
      jsonResponse({ streams: [SCHEDULED], sessions: [{ id: "g1", title: "Viewer crew #12", game: "Lethal Company", startsAt: "2026-11-28T22:15:00Z" }] }),
  });

  const link = await screen.findByRole("link", { name: /23:15\s*Lethal Company/ });
  expect(link).toHaveClass("ev", "sess");
  expect(link).toHaveAttribute("title", "Viewer crew #12");
  expect(link).toHaveAttribute("href", "/sessions?session=g1");
});

test("clicking an empty future day opens the form on that date; a past day explains why not", async () => {
  open();

  await userEvent.click(await screen.findByRole("button", { name: "Friday 4 December: plan a stream" }));
  const dialog = await screen.findByRole("dialog", { name: "Schedule a stream" });
  expect(within(dialog).getByLabelText("Date")).toHaveValue("2026-12-04");
  await userEvent.click(within(dialog).getByRole("button", { name: "Cancel" }));

  await userEvent.click(screen.getByRole("button", { name: "Tuesday 24 November: plan a stream" }));
  expect(await screen.findByText("That day has passed")).toBeInTheDocument();
});

test("the detail panel offers the actions that fit the status", async () => {
  open();
  const detail = () => document.querySelector(".detail") as HTMLElement;

  // Nothing selected: the soonest upcoming stream (the draft on 1 Dec).
  expect(await within(detail()).findByRole("heading", { name: "Phasmophobia scares" })).toBeInTheDocument();
  expect(within(detail()).getByRole("button", { name: "Publish" })).toBeInTheDocument();
  expect(within(detail()).getByText("Not on Twitch until published")).toBeInTheDocument();

  const [cancelled] = screen.getAllByTitle("Cancelled night");
  await userEvent.click(cancelled as HTMLElement);
  expect(within(detail()).getByRole("button", { name: "Reschedule" })).toBeInTheDocument();
  expect(within(detail()).queryByRole("button", { name: "Edit" })).not.toBeInTheDocument();
  expect(within(detail()).getByText(/Both down with the flu/)).toBeInTheDocument();

  const [scheduled] = screen.getAllByTitle("Lethal Company with chat");
  await userEvent.click(scheduled as HTMLElement);
  expect(within(detail()).getByText("Synced to Twitch")).toBeInTheDocument();
  expect(within(detail()).getByText("Go-live alert in #announcements")).toBeInTheDocument();
});

test("publishing a draft puts it on Twitch and says so", async () => {
  const api = open("/streams", { "POST /api/streams/s2/publish": () => jsonResponse({ ...DRAFT, status: "scheduled", syncStatus: "pending" }) });

  await userEvent.click(await screen.findByRole("button", { name: "Publish" }));

  expect(await screen.findByText("Stream published")).toBeInTheDocument();
  expect(api.mock.calls.some(([url, init]) => url === "/api/streams/s2/publish" && init?.method === "POST")).toBe(true);
});

test("creating a stream: the prototype's errors first, then a scheduled stream with the chosen category", async () => {
  const api = open("/streams", { "POST /api/streams": (init) => jsonResponse({ ...SCHEDULED, id: "new", ...(JSON.parse(String(init?.body)) as object), category: CATEGORY }, 201) });

  await userEvent.click(await screen.findByRole("button", { name: "Create stream" }));
  const dialog = await screen.findByRole("dialog", { name: "Schedule a stream" });
  await userEvent.click(within(dialog).getByRole("button", { name: "Schedule stream" }));
  expect(within(dialog).getByText("Give the stream a title so viewers know what to expect")).toBeInTheDocument();
  expect(within(dialog).getByText("Choose a category")).toBeInTheDocument();

  await userEvent.type(within(dialog).getByLabelText("Stream title"), "Lethal Company with chat");
  await userEvent.click(within(dialog).getByRole("combobox", { name: "Category" }));
  await userEvent.click(await within(dialog).findByRole("option", { name: "Lethal Company" }));
  await userEvent.type(within(dialog).getByLabelText("Tags"), "Viewer games{Enter}");
  await userEvent.click(within(dialog).getByRole("button", { name: "Schedule stream" }));

  await waitFor(() => expect(body(api, "POST", "/api/streams")).toBeDefined());
  expect(body(api, "POST", "/api/streams")).toEqual({
    title: "Lethal Company with chat",
    categoryId: "c1",
    date: "2026-11-30",
    time: "20:00",
    durationMin: 180,
    status: "scheduled",
    description: "",
    tags: ["English", "Viewer games"],
    postDiscordAlert: true,
  });
  expect(await screen.findByText("Stream scheduled")).toBeInTheDocument();
});

test("a stream changed in another tab is not overwritten", async () => {
  open("/streams?stream=s1", {
    "PUT /api/streams/s1": () => jsonResponse({ status: 412, title: "This stream changed in another tab. Reload to see the latest version" }, 412),
  });

  await userEvent.click(await screen.findByRole("button", { name: "Edit" }));
  const dialog = await screen.findByRole("dialog", { name: "Edit stream" });
  await userEvent.click(within(dialog).getByRole("button", { name: "Save changes" }));

  expect(await within(dialog).findByText("This stream changed in another tab. Reload to see the latest version")).toBeInTheDocument();
});

test("delete asks twice, then offers Undo which restores the stream", async () => {
  const api = open("/streams?stream=s1", {
    "DELETE /api/streams/s1": () => new Response(null, { status: 204 }),
    "POST /api/streams/s1/restore": () => jsonResponse(SCHEDULED),
  });

  await userEvent.click(await screen.findByRole("button", { name: "Edit" }));
  const dialog = await screen.findByRole("dialog", { name: "Edit stream" });
  await userEvent.click(within(dialog).getByRole("button", { name: "Delete" }));
  await userEvent.click(within(dialog).getByRole("button", { name: "Click again to delete" }));

  expect(await screen.findByText("Stream deleted")).toBeInTheDocument();
  await userEvent.click(screen.getByRole("button", { name: "Undo" }));
  await waitFor(() => expect(api.mock.calls.some(([url, init]) => url === "/api/streams/s1/restore" && init?.method === "POST")).toBe(true));
});

test("a failed Twitch sync shows the reason and can be retried", async () => {
  const failed = stream({ syncStatus: "failed", syncError: "Invalid category_id" });
  const api = open("/streams?stream=s1", { "POST /api/streams/s1/sync": () => jsonResponse({ ...failed, syncStatus: "pending" }) }, [failed]);

  expect(await screen.findByText("Twitch sync failed: Invalid category_id")).toBeInTheDocument();
  await userEvent.click(screen.getByRole("button", { name: "Retry" }));

  await waitFor(() => expect(api.mock.calls.some(([url, init]) => url === "/api/streams/s1/sync" && init?.method === "POST")).toBe(true));
});

test("while Twitch is not connected the banner offers Reconnect", async () => {
  open("/streams", {
    "GET /api/integrations": () => jsonResponse([{ provider: "twitch", state: "error", accountName: "troublecouple2418", connectedAt: null, permissionCount: 10, lastErrorMessage: "Twitch sign-in expired", lastSyncAt: "2026-11-28T13:32:00Z" }]),
  });

  expect(await screen.findByText("Twitch is not connected")).toBeInTheDocument();
  expect(screen.getByText(/last sync \(today, 14:32\)/)).toBeInTheDocument();
  expect(screen.getByRole("button", { name: "Reconnect Twitch" })).toBeInTheDocument();
});

test("the list view adds past streams", async () => {
  open("/streams?view=list", { "GET /api/streams/past": () => jsonResponse({ items: [stream({ id: "p1", title: "Last week", status: "ended", startsAt: "2026-11-21T19:00:00Z" })], page: 1, totalPages: 1 }) });

  expect(await screen.findByRole("heading", { name: "Past streams" })).toBeInTheDocument();
  expect(await screen.findByText("Last week")).toBeInTheDocument();
  expect(screen.queryByRole("heading", { name: "November 2026" })).not.toBeInTheDocument();
});

test("Waiting to sync turns into the result without a reload", async () => {
  // Twitch confirms after the first round of requests; the page keeps asking while a stream is pending.
  let calls = 0;
  const now = () => (++calls > 2 ? stream({}) : stream({ syncStatus: "pending" }));
  open("/streams?stream=s1", {
    "GET /api/streams": () => jsonResponse({ streams: [now()], sessions: [] }),
    "GET /api/streams/upcoming": () => jsonResponse([now()]),
  });

  expect(await screen.findByText("Waiting to sync")).toBeInTheDocument();
  expect(await screen.findByText("Synced to Twitch", {}, { timeout: 8000 })).toBeInTheDocument();
}, 10_000);

test("saving a form opened from a link (?edit=1) closes it", async () => {
  open("/streams?stream=s1&edit=1", { "PUT /api/streams/s1": () => jsonResponse({ ...SCHEDULED, title: "Renamed", etag: "42" }) });

  const dialog = await screen.findByRole("dialog", { name: "Edit stream" });
  await userEvent.click(within(dialog).getByRole("button", { name: "Save changes" }));

  expect(await screen.findByText("Stream updated")).toBeInTheDocument();
  await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
});

test("Import from Twitch brings in past broadcasts and reports what changed", async () => {
  const api = open("/streams?view=list", {
    "GET /api/streams/past": () => jsonResponse({ items: [stream({ id: "p1", title: "Surprise Just Chatting", status: "ended", category: null, startsAt: "2026-11-24T18:00:00Z" })], page: 1, totalPages: 1 }),
    "POST /api/streams/import": () => jsonResponse({ added: 1, completed: 1, alreadyKnown: 0 }),
  });

  expect(await screen.findByText("Twitch broadcast")).toBeInTheDocument();
  await userEvent.click(screen.getByRole("button", { name: "Import from Twitch" }));

  expect(await screen.findByText("Imported from Twitch")).toBeInTheDocument();
  expect(screen.getByText("1 past broadcast added · 1 planned stream completed")).toBeInTheDocument();
  expect(api.mock.calls.some(([url, init]) => url === "/api/streams/import" && init?.method === "POST")).toBe(true);
});

test("a past stream can be corrected: game, title and notes, not its times", async () => {
  const pastStream = stream({ id: "p1", title: "BIRTHDAY STREAM", status: "ended", category: null, startsAt: "2026-11-24T18:00:00Z", date: "2026-11-24", time: "19:00", durationMin: 90 });
  const api = open("/streams?stream=p1", { "PUT /api/streams/p1": (init) => jsonResponse({ ...pastStream, ...(JSON.parse(String(init?.body)) as object), category: CATEGORY }) }, [pastStream]);

  await userEvent.click(await screen.findByRole("button", { name: "Edit" }));
  const dialog = await screen.findByRole("dialog", { name: "Edit past stream" });
  expect(within(dialog).queryByLabelText("Date")).not.toBeInTheDocument();
  expect(within(dialog).queryByRole("button", { name: "Cancel stream" })).not.toBeInTheDocument();
  expect(within(dialog).getByText("Tue 24 Nov · 19:00 · 1h 30m")).toBeInTheDocument();

  await userEvent.clear(within(dialog).getByLabelText("Stream title"));
  await userEvent.type(within(dialog).getByLabelText("Stream title"), "Birthday stream");
  await userEvent.click(within(dialog).getByRole("combobox", { name: "Category" }));
  await userEvent.click(await within(dialog).findByRole("option", { name: "Lethal Company" }));
  await userEvent.click(within(dialog).getByRole("button", { name: "Save changes" }));

  await waitFor(() => expect(body(api, "PUT", "/api/streams/p1")).toMatchObject({ title: "Birthday stream", categoryId: "c1" }));
  expect(await screen.findByText("Stream updated")).toBeInTheDocument();
});

test("a stream that happened shows it was broadcast on Twitch", async () => {
  const past = stream({ id: "p1", title: "BIRTHDAY STREAM", status: "ended", syncStatus: "not_synced", twitchStreamId: "40000002", startsAt: "2026-11-24T18:00:00Z" });
  open("/streams?stream=p1", {}, [past]);

  expect(await screen.findByText("Streamed on Twitch")).toBeInTheDocument();
  expect(screen.queryByText("Not on Twitch")).not.toBeInTheDocument();
});

test("an ended stream shows its average, peak and followers", async () => {
  const past = stream({ id: "p2", title: "Measured night", status: "ended", twitchStreamId: "40000099", startsAt: "2026-11-24T18:00:00Z", stats: { avgViewers: 212.4, peakViewers: 1388, followersGained: 41, chatMessages: 4210 } });
  open("/streams?stream=p2", {}, [past]);

  const detail = await screen.findByRole("heading", { name: "Measured night" });
  const panel = detail.parentElement as HTMLElement;
  expect(within(panel).getByText("Average").nextElementSibling).toHaveTextContent("212 viewers");
  expect(within(panel).getByText("Peak").nextElementSibling).toHaveTextContent("1,388 viewers");
  expect(within(panel).getByText("Followers").nextElementSibling).toHaveTextContent("+41");
});

test("Import CSV uploads the Creator Dashboard export and reports what changed", async () => {
  const api = open("/streams?view=list", {
    "GET /api/streams/past": () => jsonResponse({ items: [], page: 1, totalPages: 1 }),
    "POST /api/streams/import-csv": () => jsonResponse({ added: 35, updated: 1, kept: 0, skippedDays: ["2026-11-15"], merged: 1 }),
  });

  await screen.findByRole("heading", { name: "No past streams yet" });
  const file = new File(["Date,Average Viewers\n"], "Analytics and Revenue by day.csv", { type: "text/csv" });
  await userEvent.upload(screen.getByLabelText("Creator Dashboard CSV"), file);

  expect(await screen.findByText("CSV imported")).toBeInTheDocument();
  expect(screen.getByText("35 past streams added · 1 stream got Twitch's numbers · 1 restarted stream joined · 1 day with different streams skipped")).toBeInTheDocument();
  const call = api.mock.calls.find(([url]) => url === "/api/streams/import-csv");
  const body = call?.[1]?.body;
  expect(body).toBeInstanceOf(FormData);
  expect((body as FormData).get("file")).toBe(file);
  expect(new Headers(call?.[1]?.headers).has("Content-Type")).toBe(false);
});

test("a CSV in the wrong layout shows which columns are missing", async () => {
  open("/streams?view=list", {
    "GET /api/streams/past": () => jsonResponse({ items: [], page: 1, totalPages: 1 }),
    "POST /api/streams/import-csv": () =>
      jsonResponse({ status: 400, title: "Check the highlighted fields", errors: { file: ["The CSV is missing these columns: Max Viewers, Minutes Streamed."] } }, 400),
  });

  await screen.findByRole("heading", { name: "No past streams yet" });
  await userEvent.upload(screen.getByLabelText("Creator Dashboard CSV"), new File(["x"], "other.csv", { type: "text/csv" }));

  expect(await screen.findByText("Could not import the CSV")).toBeInTheDocument();
  expect(screen.getByText("The CSV is missing these columns: Max Viewers, Minutes Streamed.")).toBeInTheDocument();
});

test("Clip from VOD clips a moment of an ended stream and links to Twitch's editor", async () => {
  const past = stream({ id: "p3", title: "BIRTHDAY STREAM", status: "ended", twitchStreamId: "316285967443", startsAt: "2026-11-24T11:55:00Z", durationMin: 535 });
  let sent: unknown;
  open("/streams?stream=p3", {
    "POST /api/streams/p3/clip": (init) => {
      sent = JSON.parse(String(init?.body));
      return jsonResponse({ id: "VodClip", editUrl: "https://clips.twitch.tv/VodClip/edit" });
    },
  }, [past]);

  await userEvent.click(await screen.findByRole("button", { name: "Clip from VOD" }));
  const dialog = await screen.findByRole("dialog", { name: "Clip from the recording" });
  expect(within(dialog).getByLabelText("Title")).toHaveValue("BIRTHDAY STREAM");
  await userEvent.type(within(dialog).getByLabelText("Clip ends at"), "4:00:00");
  await userEvent.clear(within(dialog).getByLabelText("Length (seconds)"));
  await userEvent.type(within(dialog).getByLabelText("Length (seconds)"), "20");
  await userEvent.click(within(dialog).getByRole("button", { name: "Make clip" }));

  expect(await within(dialog).findByRole("link", { name: "Edit the clip on Twitch" })).toHaveAttribute("href", "https://clips.twitch.tv/VodClip/edit");
  expect(sent).toEqual({ end: "4:00:00", duration: 20, title: "BIRTHDAY STREAM" });
});

test("Clip from VOD shows the server's message under the field", async () => {
  const past = stream({ id: "p3", title: "BIRTHDAY STREAM", status: "ended", twitchStreamId: "1", startsAt: "2026-11-24T11:55:00Z" });
  open("/streams?stream=p3", {
    "POST /api/streams/p3/clip": () => jsonResponse({ status: 400, title: "Check the highlighted fields", errors: { end: ["The stream lasted 3h, so the clip has to end before that"] } }, 400),
  }, [past]);

  await userEvent.click(await screen.findByRole("button", { name: "Clip from VOD" }));
  const dialog = await screen.findByRole("dialog", { name: "Clip from the recording" });
  await userEvent.type(within(dialog).getByLabelText("Clip ends at"), "9:00:00");
  await userEvent.click(within(dialog).getByRole("button", { name: "Make clip" }));

  expect(await within(dialog).findByText("The stream lasted 3h, so the clip has to end before that")).toBeInTheDocument();
});

test("a link to a stream outside the shown month opens it in its own month", async () => {
  const old = stream({ id: "old1", title: "Summer marathon", startsAt: "2026-08-10T18:00:00Z", date: "2026-08-10", status: "ended" });
  const api = open("/streams?stream=old1", { "GET /api/streams/old1": () => jsonResponse(old) });
  expect(await screen.findByRole("heading", { name: "Summer marathon" })).toBeInTheDocument();
  await waitFor(() => expect(api.mock.calls.some(([u]) => String(u).startsWith("/api/streams?from=2026-07-27"))).toBe(true));
});
