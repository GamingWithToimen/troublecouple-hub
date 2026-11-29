import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { AppRoutes } from "../../app/router";
import { SESSION, jsonResponse, renderWithProviders, signedIn } from "../../test/render";

const CONNECTED = { ...SESSION, integrations: { twitch: "connected", discord: "connected" } };
const NOTIFICATIONS = {
  onGoLive: true, onScheduleChange: true, onClipViews: true, onRaid: false, goLiveChannelId: "c2", mention: "role:r1", template: "x", welcomeTemplate: "y", logChannelId: null,
  channels: [{ id: "c1", name: "announcements" }, { id: "c3", name: "general" }],
  roles: [{ id: "r1", name: "Stream Pings" }],
};

function open(extra: Parameters<typeof signedIn>[0] = {}) {
  const api = signedIn({
    "GET /api/auth/session": () => jsonResponse(CONNECTED),
    "GET /api/discord/notifications": () => jsonResponse(NOTIFICATIONS),
    "GET /api/discord/server": () => jsonResponse({ members: 3184 }),
    ...extra,
  });
  renderWithProviders(<AppRoutes />, { path: "/clips?announce=1", session: CONNECTED });
  return api;
}

const posts = (api: ReturnType<typeof open>) => api.mock.calls.filter(([url, init]) => String(url) === "/api/discord/announcements" && init?.method === "POST");

afterEach(() => vi.unstubAllGlobals());

test("announcement needs a message and confirms everyone", async () => {
  const api = open({ "POST /api/discord/announcements": () => jsonResponse({ id: "a1", status: "pending", channel: "#announcements" }, 202) });
  // The form replaces the loading state once the channels are in.
  expect(await screen.findByRole("combobox", { name: "Channel" })).toHaveValue("c1");
  const dialog = screen.getByRole("dialog", { name: "Post a Discord announcement" });

  await userEvent.clear(within(dialog).getByRole("textbox", { name: "Message" }));
  await userEvent.click(within(dialog).getByRole("button", { name: "Post now" }));
  expect(within(dialog).getByText("Write a message first")).toBeVisible();
  expect(posts(api)).toHaveLength(0);

  await userEvent.type(within(dialog).getByRole("textbox", { name: "Message" }), "Finale tonight!");
  await userEvent.selectOptions(within(dialog).getByRole("combobox", { name: "Mention" }), "everyone");
  expect(within(dialog).getByText("This notifies all 3,184 members.")).toBeInTheDocument();
  await userEvent.click(within(dialog).getByRole("button", { name: "Post now" }));
  expect(posts(api)).toHaveLength(0);

  await userEvent.click(within(dialog).getByRole("checkbox", { name: "Notify everyone" }));
  await userEvent.click(within(dialog).getByRole("button", { name: "Post now" }));

  expect(await screen.findByText("Announcement posted")).toBeInTheDocument();
  expect(screen.getByText("TC Bot posted in #announcements.")).toBeInTheDocument();
  expect(JSON.parse(String(posts(api)[0]?.[1]?.body))).toMatchObject({ channelId: "c1", mention: "everyone", message: "Finale tonight!", confirmEveryone: true });
});

test("the same modal sends the same idempotency key on a double click", async () => {
  let release: () => void = () => undefined;
  const api = open({
    "POST /api/discord/announcements": () =>
      new Promise<Response>((resolve) => {
        release = () => resolve(jsonResponse({ id: "a1", status: "pending", channel: "#announcements" }, 202));
      }),
  });
  const post = await screen.findByRole("button", { name: "Post now" });

  await userEvent.click(post);
  await userEvent.click(post);
  release();
  await waitFor(() => expect(posts(api).length).toBeGreaterThan(0));
  const keys = posts(api).map(([, init]) => new Headers(init?.headers).get("Idempotency-Key"));
  expect(keys[0]).toMatch(/[0-9a-f-]{36}/);
  expect(new Set(keys).size).toBe(1);
});
