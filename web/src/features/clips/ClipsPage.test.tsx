import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { AppRoutes } from "../../app/router";
import { SESSION, jsonResponse, renderWithProviders, signedIn } from "../../test/render";
import type { Clip, ClipPage } from "./api";

const clip = (over: Partial<Clip>): Clip => ({
  id: "c1",
  kind: "clip",
  title: "Quota or divorce",
  game: "Lethal Company",
  creatorName: "pixelpanda_",
  createdAt: "2026-11-27T20:30:00Z",
  durationSec: 28,
  views: 1520,
  viewsFirst24h: 900,
  status: "published",
  thumbnailUrl: "https://clips.test/c1.jpg",
  url: "https://clips.twitch.tv/QuotaOrDivorce",
  streamId: null,
  ...over,
});

const CLIPS = [
  clip({}),
  clip({ id: "c2", title: "The ghost was RIGHT there", game: "Phasmophobia", creatorName: "BramBraadworst", status: "processing", views: 300, viewsFirst24h: 300 }),
  clip({ id: "h1", kind: "highlight", title: "Best of November", creatorName: "TroubleCouple", status: "published", durationSec: 723, views: 80, viewsFirst24h: 10 }),
];

const page = (items: Clip[], over: Partial<ClipPage> = {}): ClipPage => ({
  items,
  page: 1,
  totalPages: 1,
  total: 3,
  matching: items.length,
  facets: { all: 3, clips: 2, highlights: 1, games: ["Lethal Company", "Phasmophobia"], totalViews: 1900 },
  ...over,
});

beforeEach(() => {
  vi.useFakeTimers({ now: new Date("2026-11-28T13:50:00Z"), toFake: ["Date"] });
});

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

function open(path = "/clips", extra: Parameters<typeof signedIn>[0] = {}, items: Clip[] = CLIPS) {
  const api = signedIn({
    "GET /api/clips": () => jsonResponse(page(items)),
    "GET /api/clips/to-review": () => jsonResponse({ count: 1 }),
    ...extra,
  });
  renderWithProviders(<AppRoutes />, { path, session: SESSION });
  return api;
}

const listCalls = (api: ReturnType<typeof open>) => api.mock.calls.map(([url]) => String(url)).filter((u) => u.startsWith("/api/clips?") || u === "/api/clips");

test("filters live in the URL and survive a reload", async () => {
  const api = open("/clips?q=ghost&type=clip&sort=views&view=list");

  expect(await screen.findByText("The ghost was RIGHT there")).toBeInTheDocument();
  expect(listCalls(api).at(-1)).toBe("/api/clips?q=ghost&type=clip&sort=views");
  expect(screen.getByRole("searchbox", { name: "Search clips" })).toHaveValue("ghost");
  expect(screen.getByRole("combobox", { name: "Sort" })).toHaveValue("views");
  expect(screen.getByRole("button", { name: "List view" })).toHaveAttribute("aria-pressed", "true");
  expect(document.querySelector(".mlist")).toBeInTheDocument();

  await userEvent.selectOptions(screen.getByRole("combobox", { name: "Game" }), "Phasmophobia");
  await waitFor(() => expect(listCalls(api).at(-1)).toBe("/api/clips?q=ghost&type=clip&game=Phasmophobia&sort=views"));
});

test("unknown filter values in the URL fall back to the defaults", async () => {
  const api = open("/clips?status=foo&sort=bar&type=x&view=tiles");

  expect(await screen.findByText("Quota or divorce")).toBeInTheDocument();
  expect(listCalls(api).at(-1)).toBe("/api/clips");
  expect(screen.getByRole("combobox", { name: "Status" })).toHaveValue("all");
  expect(screen.getByRole("combobox", { name: "Sort" })).toHaveValue("new");
  expect(screen.getByRole("button", { name: /^All/ })).toHaveAttribute("aria-pressed", "true");
  expect(document.querySelector(".mgrid")).toBeInTheDocument();
});

test("type segment shows counts and Clear filters resets everything", async () => {
  const api = open("/clips?q=quota&status=published");

  await screen.findByText("Quota or divorce");
  const type = screen.getByRole("group", { name: "Type" });
  expect(within(type).getByRole("button", { name: /^All/ })).toHaveTextContent("All3");
  expect(within(type).getByRole("button", { name: /^Clips/ })).toHaveTextContent("Clips2");
  expect(within(type).getByRole("button", { name: /^Highlights/ })).toHaveTextContent("Highlights1");
  expect(screen.getByText(/3 clips and highlights with 1.9K total views/)).toBeInTheDocument();

  await userEvent.click(screen.getByRole("button", { name: "Clear filters" }));
  await waitFor(() => expect(listCalls(api).at(-1)).toBe("/api/clips"));
  expect(screen.getByRole("searchbox", { name: "Search clips" })).toHaveValue("");
  expect(screen.queryByRole("button", { name: "Clear filters" })).not.toBeInTheDocument();
});

test("no matches shows the empty state with Clear all filters", async () => {
  open("/clips?q=nothing", {}, []);

  expect(await screen.findByRole("heading", { name: "No clips match these filters" })).toBeInTheDocument();
  expect(screen.getByText(/Showing/)).toHaveTextContent("Showing 0 of 3");
  expect(screen.getByRole("button", { name: "Clear all filters" })).toBeInTheDocument();
});

test("the modal changes the status with Undo", async () => {
  const sent: unknown[] = [];
  open("/clips", {
    "GET /api/clips/c1": () => jsonResponse(CLIPS[0]),
    "PATCH /api/clips/c1": (init) => {
      const body = JSON.parse(String(init?.body)) as { status: Clip["status"] };
      sent.push(body);
      return jsonResponse({ ...CLIPS[0], status: body.status });
    },
  });

  await userEvent.click(await screen.findByRole("button", { name: /Quota or divorce/ }));
  const dialog = await screen.findByRole("dialog", { name: "Quota or divorce" });
  expect(within(dialog).getByText("Clipped by pixelpanda_", { exact: false })).toBeInTheDocument();
  expect(within(dialog).getByText("First 24 h")).toBeInTheDocument();
  expect(within(dialog).queryByText("Likes")).not.toBeInTheDocument();
  expect(within(dialog).queryByRole("option", { name: "Processing" })).not.toBeInTheDocument(); // only sync sets it (D6)

  await userEvent.selectOptions(within(dialog).getByRole("combobox", { name: "Status" }), "archived");
  expect(await screen.findByText("Clip archived")).toBeInTheDocument();
  await userEvent.click(screen.getByRole("button", { name: "Undo" }));

  await waitFor(() => expect(sent).toEqual([{ status: "archived" }, { status: "published" }]));
});

test("a clip still in review has no Undo, because Processing cannot be set by hand", async () => {
  open("/clips?clip=c2", {
    "GET /api/clips/c2": () => jsonResponse(CLIPS[1]),
    "PATCH /api/clips/c2": () => jsonResponse({ ...CLIPS[1], status: "published" }),
  });

  const dialog = await screen.findByRole("dialog", { name: "The ghost was RIGHT there" });
  expect(within(dialog).getByRole("combobox", { name: "Status" })).toHaveValue("processing");
  await userEvent.selectOptions(within(dialog).getByRole("combobox", { name: "Status" }), "published");

  expect(await screen.findByText("Clip published")).toBeInTheDocument();
  expect(screen.queryByRole("button", { name: "Undo" })).not.toBeInTheDocument();
});

test("archiving a highlight asks first and says it is deleted on Twitch", async () => {
  const sent: unknown[] = [];
  open("/clips?clip=h1", {
    "GET /api/clips/h1": () => jsonResponse(CLIPS[2]),
    "PATCH /api/clips/h1": (init) => {
      sent.push(JSON.parse(String(init?.body)));
      return jsonResponse({ ...CLIPS[2], status: "archived" });
    },
  });

  const dialog = await screen.findByRole("dialog", { name: "Best of November" });
  expect(within(dialog).getByText("Highlight exported by TroubleCouple", { exact: false })).toBeInTheDocument();
  await userEvent.selectOptions(within(dialog).getByRole("combobox", { name: "Status" }), "archived");

  expect(within(dialog).getByText("Archive this highlight? It will be deleted on Twitch.")).toBeInTheDocument();
  expect(sent).toEqual([]);
  await userEvent.click(within(dialog).getByRole("button", { name: "Archive and delete on Twitch" }));

  expect(await screen.findByText("Highlight archived")).toBeInTheDocument();
  expect(screen.getByText("It is deleted on Twitch in a few seconds unless you undo.")).toBeInTheDocument();
  expect(sent).toEqual([{ status: "archived" }]);
});

test("Copy link copies the Twitch URL", async () => {
  const writeText = vi.fn(async () => {});
  vi.stubGlobal("navigator", { ...navigator, clipboard: { writeText } });
  open("/clips?clip=c1", { "GET /api/clips/c1": () => jsonResponse(CLIPS[0]) });

  const dialog = await screen.findByRole("dialog", { name: "Quota or divorce" });
  expect(within(dialog).getByRole("button", { name: "Share to Discord" })).toBeDisabled();
  await userEvent.click(within(dialog).getByRole("button", { name: "Copy link" }));

  expect(writeText).toHaveBeenCalledWith("https://clips.twitch.tv/QuotaOrDivorce");
  expect(await screen.findByText("Link copied")).toBeInTheDocument();
});

test("Sync from Twitch reports what arrived", async () => {
  const api = open("/clips", { "POST /api/clips/sync": () => jsonResponse({ added: 2, updated: 5 }) });

  await screen.findByText("Quota or divorce");
  await userEvent.click(screen.getByRole("button", { name: "Sync from Twitch" }));

  expect(await screen.findByText("2 new clips from Twitch")).toBeInTheDocument();
  expect(api.mock.calls.some(([url, init]) => url === "/api/clips/sync" && init?.method === "POST")).toBe(true);
  expect(screen.getByRole("link", { name: "New highlight" })).toHaveAttribute("href", "https://dashboard.twitch.tv/u/troublecouple/content/video-producer");
});

test("the search box keeps spaces while typing a few words", async () => {
  const api = open("/clips");

  await screen.findByText("Quota or divorce");
  await userEvent.type(screen.getByRole("searchbox", { name: "Search clips" }), "quota or");

  expect(screen.getByRole("searchbox", { name: "Search clips" })).toHaveValue("quota or");
  await waitFor(() => expect(listCalls(api).at(-1)).toBe("/api/clips?q=quota+or"));
});

test("a highlight archived straight from review can still be undone, as a draft", async () => {
  const sent: unknown[] = [];
  const fresh = { ...CLIPS[2], status: "processing" as const };
  open("/clips?clip=h1", {
    "GET /api/clips/h1": () => jsonResponse(fresh),
    "PATCH /api/clips/h1": (init) => {
      const body = JSON.parse(String(init?.body)) as { status: Clip["status"] };
      sent.push(body);
      return jsonResponse({ ...fresh, status: body.status });
    },
  });

  const dialog = await screen.findByRole("dialog", { name: "Best of November" });
  await userEvent.selectOptions(within(dialog).getByRole("combobox", { name: "Status" }), "archived");
  await userEvent.click(within(dialog).getByRole("button", { name: "Archive and delete on Twitch" }));

  expect(await screen.findByText("It is deleted on Twitch in a few seconds unless you undo. Undo keeps it as a draft.")).toBeInTheDocument();
  await userEvent.click(screen.getByRole("button", { name: "Undo" }));
  await waitFor(() => expect(sent).toEqual([{ status: "archived" }, { status: "draft" }]));
});

test("Import all from Twitch brings in the channel's existing clips", async () => {
  const api = open("/clips", { "POST /api/clips/import": () => jsonResponse({ added: 212, updated: 3 }) });

  await screen.findByText("Quota or divorce");
  await userEvent.click(screen.getByRole("button", { name: "Import all from Twitch" }));

  expect(await screen.findByText("212 clips imported from Twitch")).toBeInTheDocument();
  expect(screen.getByText("Older clips are marked Published; clips from the last two days wait for review.")).toBeInTheDocument();
  expect(api.mock.calls.some(([url, init]) => url === "/api/clips/import" && init?.method === "POST")).toBe(true);
});

/** A stand-in for XMLHttpRequest (uploads use it for progress); `answer` decides each response by file name. */
function stubUploads(answer: (file: File) => { status: number; body: unknown }) {
  const sent: File[] = [];
  class FakeXhr {
    upload: { onprogress: ((e: { lengthComputable: boolean; loaded: number; total: number }) => void) | null } = { onprogress: null };
    status = 0;
    responseText = "";
    onload: (() => void) | null = null;
    onerror: (() => void) | null = null;
    withCredentials = false;
    open() {}
    setRequestHeader() {}
    send(form: FormData) {
      const file = form.get("file") as File;
      sent.push(file);
      setTimeout(() => {
        this.upload.onprogress?.({ lengthComputable: true, loaded: 50, total: 100 });
        const { status, body } = answer(file);
        this.status = status;
        this.responseText = JSON.stringify(body);
        this.onload?.();
      }, 0);
    }
  }
  vi.stubGlobal("XMLHttpRequest", FakeXhr);
  return sent;
}

test("uploading mp4 files adds them as clips and reports what happened", async () => {
  const sent = stubUploads((f) => ({ status: 201, body: clip({ id: f.name, kind: "upload", title: f.name.replace(".mp4", ""), status: "draft" }) }));
  open("/clips");

  await screen.findByText("Quota or divorce");
  const files = [new File(["a"], "Cake fail.mp4", { type: "video/mp4" }), new File(["b"], "Raid hype.mp4", { type: "video/mp4" })];
  await userEvent.upload(screen.getByLabelText("mp4 files to upload"), files);

  expect(await screen.findByText("2 clips uploaded")).toBeInTheDocument();
  expect(screen.getByText("They are Drafts until you publish them.")).toBeInTheDocument();
  expect(sent.map((f) => f.name)).toEqual(["Cake fail.mp4", "Raid hype.mp4"]);
});

test("a refused upload says which file and why", async () => {
  stubUploads(() => ({ status: 400, body: { status: 400, title: "Check the highlighted fields", errors: { file: ["Only mp4 files can be uploaded."] } } }));
  open("/clips");

  await screen.findByText("Quota or divorce");
  await userEvent.upload(screen.getByLabelText("mp4 files to upload"), new File(["x"], "holiday.mp4", { type: "video/mp4" }));

  expect(await screen.findByText("Could not upload holiday.mp4")).toBeInTheDocument();
  expect(screen.getByText("Only mp4 files can be uploaded.")).toBeInTheDocument();
});

test("an uploaded clip plays in the preview", async () => {
  const upload = clip({ id: "u1", kind: "upload", title: "Cake fail", creatorName: "Tijme", status: "draft", url: "/api/clips/u1/media", thumbnailUrl: "" });
  open("/clips?clip=u1", { "GET /api/clips/u1": () => jsonResponse(upload) }, [upload]);

  const dialog = await screen.findByRole("dialog", { name: "Cake fail" });
  expect(within(dialog).getByText("Uploaded by Tijme", { exact: false })).toBeInTheDocument();
  expect(dialog.querySelector("video")).toHaveAttribute("src", "/api/clips/u1/media");
});

test("an uploaded clip can be removed after confirming", async () => {
  const upload = clip({ id: "u1", kind: "upload", title: "Cake fail", creatorName: "Tijme", status: "draft", url: "/api/clips/u1/media", thumbnailUrl: "" });
  const api = open("/clips?clip=u1", { "GET /api/clips/u1": () => jsonResponse(upload), "DELETE /api/clips/u1": () => new Response(null, { status: 204 }) }, [upload]);

  const dialog = await screen.findByRole("dialog", { name: "Cake fail" });
  await userEvent.click(within(dialog).getByRole("button", { name: "Remove" }));
  expect(api.mock.calls.some(([, init]) => init?.method === "DELETE")).toBe(false);
  await userEvent.click(within(dialog).getByRole("button", { name: "Remove for good" }));

  expect(await screen.findByText("Upload removed")).toBeInTheDocument();
  await waitFor(() => expect(screen.queryByRole("dialog", { name: "Cake fail" })).not.toBeInTheDocument());
  expect(api.mock.calls.some(([url, init]) => String(url) === "/api/clips/u1" && init?.method === "DELETE")).toBe(true);
});

test("twitch clips cannot be removed, only archived", async () => {
  open("/clips?clip=c1", { "GET /api/clips/c1": () => jsonResponse(clip({})) });

  const dialog = await screen.findByRole("dialog", { name: "Quota or divorce" });
  expect(within(dialog).queryByRole("button", { name: "Remove" })).not.toBeInTheDocument();
});

test("share to discord posts the clip", async () => {
  const connected = { ...SESSION, integrations: { twitch: "connected", discord: "connected" } };
  const api = signedIn({
    "GET /api/auth/session": () => jsonResponse(connected),
    "GET /api/clips": () => jsonResponse(page(CLIPS)),
    "GET /api/clips/to-review": () => jsonResponse({ count: 1 }),
    "GET /api/clips/c1": () => jsonResponse(clip({})),
    "POST /api/clips/c1/share": () => jsonResponse({ channel: "#stream-clips" }, 202),
  });
  renderWithProviders(<AppRoutes />, { path: "/clips?clip=c1", session: connected });

  const dialog = await screen.findByRole("dialog", { name: "Quota or divorce" });
  await userEvent.click(within(dialog).getByRole("button", { name: "Share to Discord" }));

  expect(await screen.findByText("Shared to Discord")).toBeInTheDocument();
  expect(screen.getByText("TC Bot posted it in #stream-clips.")).toBeInTheDocument();
  expect(api.mock.calls.some(([url, init]) => String(url) === "/api/clips/c1/share" && init?.method === "POST")).toBe(true);
});
