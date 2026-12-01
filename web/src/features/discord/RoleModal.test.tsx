import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { AppRoutes } from "../../app/router";
import { SESSION, jsonResponse, renderWithProviders, signedIn } from "../../test/render";

const CONNECTED = { ...SESSION, integrations: { twitch: "connected", discord: "connected" } };
const PINGS = { id: "r1", name: "Stream Pings", color: "#fbbf24", members: 1204, managed: false, syncedWithTwitch: false, hoist: false, mentionable: true };
const SUBS = { id: "r3", name: "Twitch Subscriber", color: "#c084fc", members: 146, managed: true, syncedWithTwitch: true, hoist: true, mentionable: false };

function open(extra: Parameters<typeof signedIn>[0] = {}) {
  const api = signedIn({
    "GET /api/auth/session": () => jsonResponse(CONNECTED),
    "GET /api/discord/server": () =>
      jsonResponse({ name: "TroubleCouple Clubhouse", iconUrl: null, guildId: "42", boostTier: 2, boostCount: 9, createdAt: "2023-03-04T00:00:00Z", members: 3184, online: 248, joinedThisWeek: 41, leftThisWeek: 6 }),
    "GET /api/discord/roles": () => jsonResponse([SUBS, PINGS]),
    "GET /api/discord/channels": () => jsonResponse([]),
    "GET /api/discord/messages/recent": () => jsonResponse([]),
    "GET /api/streams/upcoming": () => jsonResponse([]),
    ...extra,
  });
  renderWithProviders(<AppRoutes />, { path: "/discord", session: CONNECTED });
  return api;
}

const calls = (api: ReturnType<typeof open>, method: string, path: string) =>
  api.mock.calls.filter(([url, init]) => String(url) === path && (init?.method ?? "GET") === method);

afterEach(() => {
  vi.unstubAllGlobals();
});

test("new role validates and announces itself", async () => {
  const api = open({
    "POST /api/discord/roles": () => jsonResponse({ id: "r9", name: "Lethal crew", color: "#ff6600", members: 0, managed: false, syncedWithTwitch: false, hoist: true, mentionable: false }, 201),
  });

  await userEvent.click(await screen.findByRole("button", { name: "New role" }));
  const dialog = await screen.findByRole("dialog", { name: "New role" });
  await userEvent.click(within(dialog).getByRole("button", { name: "Create role" }));
  expect(within(dialog).getByText("Give the role a name")).toBeInTheDocument();
  expect(calls(api, "POST", "/api/discord/roles")).toHaveLength(0);

  await userEvent.type(within(dialog).getByLabelText("Name"), "Lethal crew");
  const hex = within(dialog).getByLabelText("Color");
  await userEvent.clear(hex);
  await userEvent.type(hex, "#ff66");
  await userEvent.click(within(dialog).getByRole("button", { name: "Create role" }));
  expect(within(dialog).getByText("Pick a color like #99aab5")).toBeInTheDocument();
  await userEvent.type(hex, "00");
  await userEvent.click(within(dialog).getByRole("switch", { name: "Show separately in the member list" }));
  await userEvent.click(within(dialog).getByRole("button", { name: "Create role" }));

  await waitFor(() => expect(calls(api, "POST", "/api/discord/roles")).toHaveLength(1));
  expect(JSON.parse(String(calls(api, "POST", "/api/discord/roles")[0]?.[1]?.body))).toEqual({ name: "Lethal crew", color: "#ff6600", hoist: true, mentionable: false });
  expect(await screen.findByText("Role created")).toBeInTheDocument();
  expect(screen.getByText("Lethal crew is now on the Discord server.")).toBeInTheDocument();
});

test("a preset swatch sets the color", async () => {
  open();
  await userEvent.click(await screen.findByRole("button", { name: "New role" }));
  const dialog = await screen.findByRole("dialog", { name: "New role" });
  const [, swatch] = within(dialog).getAllByRole("radio");
  if (!swatch) throw new Error("no swatches");
  await userEvent.click(swatch);
  expect(within(dialog).getByLabelText("Color")).toHaveValue(swatch.getAttribute("value"));
});

test("delete asks once more", async () => {
  const api = open({
    "PUT /api/discord/roles/r1": () => jsonResponse(PINGS),
    "DELETE /api/discord/roles/r1": () => new Response(null, { status: 204 }),
  });

  await userEvent.click(await screen.findByRole("button", { name: /Stream Pings/ }));
  const dialog = await screen.findByRole("dialog", { name: "Edit role" });
  expect(within(dialog).getByLabelText("Name")).toHaveValue("Stream Pings");
  expect(within(dialog).getByRole("switch", { name: "Anyone can @mention this role" })).toBeChecked();
  await userEvent.click(within(dialog).getByRole("button", { name: "Delete" }));
  expect(calls(api, "DELETE", "/api/discord/roles/r1")).toHaveLength(0);
  await userEvent.click(within(dialog).getByRole("button", { name: "Click again to delete" }));

  await waitFor(() => expect(calls(api, "DELETE", "/api/discord/roles/r1")).toHaveLength(1));
  expect(await screen.findByText("Role deleted")).toBeInTheDocument();
});

test("managed roles are not editable", async () => {
  open();
  await screen.findByRole("button", { name: /Stream Pings/ });
  expect(screen.queryByRole("button", { name: /Twitch Subscriber/ })).not.toBeInTheDocument();
  expect(screen.getByText("Twitch Subscriber")).toBeInTheDocument();
});
