import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { AppRoutes } from "../../app/router";
import { browser } from "../../lib/browser";
import { SESSION, jsonResponse, renderWithProviders, signedIn } from "../../test/render";

const CONNECTED = { ...SESSION, integrations: { twitch: "connected", discord: "connected" } };

const INTEGRATIONS = (discord: string) => [
  { provider: "twitch", state: "connected", accountName: "troublecouple", connectedAt: null, permissionCount: 12, lastErrorMessage: null },
  { provider: "discord", state: discord, accountName: discord === "connected" ? "TroubleCouple Clubhouse" : null, connectedAt: null, permissionCount: 13, lastErrorMessage: null },
];

function open(path: string, extra: Parameters<typeof signedIn>[0] = {}, discord = "disconnected") {
  const go = vi.spyOn(browser, "go").mockImplementation(() => undefined);
  const api = signedIn({
    "GET /api/auth/session": () => jsonResponse(discord === "connected" ? CONNECTED : SESSION),
    "GET /api/integrations": () => jsonResponse(INTEGRATIONS(discord)),
    ...extra,
  });
  renderWithProviders(<AppRoutes />, { path, session: discord === "connected" ? CONNECTED : SESSION });
  return { api, go };
}

afterEach(() => {
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
});

test("connect starts with the permissions and authorizes on Discord", async () => {
  const { go } = open("/settings/integrations");

  await userEvent.click(await screen.findByRole("button", { name: "Connect Discord" }));
  const dialog = await screen.findByRole("dialog", { name: "Connect Discord" });
  expect(within(dialog).getByText("Add TC Bot to post go-live alerts")).toBeInTheDocument();
  await userEvent.click(within(dialog).getByRole("button", { name: "Authorize on Discord" }));

  expect(go).toHaveBeenCalledWith("/api/integrations/discord/connect");
  expect(await screen.findByText("Waiting for Discord…")).toBeInTheDocument();
});

test("choosing a server installs the bot for that server", async () => {
  const { go } = open("/settings/integrations?discord=choose", {
    "GET /api/integrations/discord/guilds": () =>
      jsonResponse([
        { id: "42", name: "TroubleCouple Clubhouse", iconUrl: null, role: "Owner" },
        { id: "43", name: "Squad Goals NL", iconUrl: null, role: "Admin" },
      ]),
  });

  const dialog = await screen.findByRole("dialog", { name: "Choose a server" });
  expect(await within(dialog).findByRole("radio", { name: /TroubleCouple Clubhouse/ })).toBeChecked();
  await userEvent.click(within(dialog).getByRole("radio", { name: /Squad Goals NL/ }));
  await userEvent.click(within(dialog).getByRole("button", { name: "Add TC Bot" }));

  expect(go).toHaveBeenCalledWith("/api/integrations/discord/install?guildId=43");
});

test("after the install the success step names the server and channel", async () => {
  open("/settings/integrations?discord=connected", {
    "GET /api/discord/notifications": () => jsonResponse({ goLiveChannelId: "c2", channels: [{ id: "c2", name: "live-now" }], roles: [], mention: "none", template: "x", welcomeTemplate: "y" }),
  }, "connected");

  const dialog = await screen.findByRole("dialog", { name: "Discord connected" });
  expect(await within(dialog).findByText("TC Bot joined TroubleCouple Clubhouse. Go-live alerts will post in #live-now.")).toBeInTheDocument();
});

test("a failed connect explains why and offers try again", async () => {
  const { go } = open("/settings/integrations?discord=failed&reason=declined");

  const dialog = await screen.findByRole("dialog", { name: "Could not connect Discord" });
  expect(within(dialog).getByText("Discord was not authorized, so nothing changed.")).toBeInTheDocument();
  await userEvent.click(within(dialog).getByRole("button", { name: "Try again" }));

  expect(go).toHaveBeenCalledWith("/api/integrations/discord/connect");
});

test("disconnect can also remove the bot", async () => {
  const { api } = open("/settings/integrations", { "DELETE /api/integrations/discord": () => new Response(null, { status: 204 }) }, "connected");

  const [, discordDisconnect] = await screen.findAllByRole("button", { name: "Disconnect" });
  if (!discordDisconnect) throw new Error("no Discord card");
  await userEvent.click(discordDisconnect);
  const dialog = await screen.findByRole("dialog", { name: "Disconnect Discord?" });
  expect(within(dialog).getByText("TC Bot stops posting go-live alerts")).toBeInTheDocument();
  await userEvent.click(within(dialog).getByRole("checkbox", { name: "Also remove TC Bot from the server" }));
  await userEvent.click(within(dialog).getByRole("button", { name: "Disconnect" }));

  await waitFor(() => expect(api.mock.calls.some(([url, init]) => String(url) === "/api/integrations/discord?leaveServer=true" && init?.method === "DELETE")).toBe(true));
});

test("a crafted reason in the link is not shown as text", async () => {
  open(`/settings/integrations?discord=failed&reason=${encodeURIComponent("Your account is locked, call 0800-FAKE")}`);

  const dialog = await screen.findByRole("dialog", { name: "Could not connect Discord" });
  expect(within(dialog).queryByText(/0800-FAKE/)).not.toBeInTheDocument();
  expect(within(dialog).getByText("Something went wrong on the way back from Discord. Nothing was changed.")).toBeInTheDocument();
});
