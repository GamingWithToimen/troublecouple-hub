import { screen, within } from "@testing-library/react";
import { jsonResponse, renderWithProviders } from "../../test/render";
import { OverviewPage } from "./OverviewPage";

const WORKSPACE = { name: "TroubleCouple", timeZone: "Europe/Amsterdam", twitchChannelLogin: "troublecouple" };

afterEach(() => vi.unstubAllGlobals());

test("loads the workspace from the API and greets it", async () => {
  vi.stubGlobal("fetch", vi.fn(async () => jsonResponse(WORKSPACE)));
  renderWithProviders(<OverviewPage />);

  expect(await screen.findByRole("heading", { level: 2, name: /, TroubleCouple$/ })).toBeInTheDocument();
  expect(fetch).toHaveBeenCalledWith("/api/workspace", expect.anything());
  expect(screen.getByText("twitch.tv/troublecouple")).toBeInTheDocument();
});

test("follows the prototype's layout with honest empty states before Twitch and Discord are connected", async () => {
  vi.stubGlobal("fetch", vi.fn(async () => jsonResponse(WORKSPACE)));
  renderWithProviders(<OverviewPage />);
  await screen.findByText("twitch.tv/troublecouple");

  const status = screen.getByRole("region", { name: "Stream status" });
  expect(within(status).getByText("Offline")).toBeInTheDocument();
  expect(within(status).getByRole("heading", { name: "No stream planned yet" })).toBeInTheDocument();

  const week = screen.getByRole("region", { name: /Last 7 days/ });
  for (const kpi of ["Average viewers", "Followers gained", "Peak viewers", "Hours streamed"]) expect(within(week).getByText(kpi)).toBeInTheDocument();
  expect(within(week).getAllByText("–")).toHaveLength(4);
  for (const action of ["Plan a session", "Announce on Discord", "Review clips", "Held messages"]) {
    expect(within(week).getByRole("link", { name: action })).toBeInTheDocument();
  }

  expect(screen.getByRole("heading", { name: "No streams yet" })).toBeInTheDocument();
  expect(screen.getByRole("heading", { name: "Discord is not connected" })).toBeInTheDocument();
  expect(screen.getByRole("link", { name: "Connect Discord" })).toHaveAttribute("href", "/settings/integrations");
  expect(screen.getByRole("heading", { name: "No clips yet" })).toBeInTheDocument();
  expect(screen.getByRole("heading", { name: "No events planned" })).toBeInTheDocument();
});

test("shows a skeleton while loading", () => {
  vi.stubGlobal("fetch", vi.fn(() => new Promise(() => {})));
  const { container } = renderWithProviders(<OverviewPage />);
  expect(container.querySelector(".sk")).toBeInTheDocument();
});

test("an API failure shows the cause and a retry, and keeps the layout", async () => {
  const fetchMock = vi.fn(async () => jsonResponse({ status: 500, title: "Something went wrong on our side", detail: "Try again in a moment.", traceId: "00-x" }, 500));
  vi.stubGlobal("fetch", fetchMock);
  renderWithProviders(<OverviewPage />);

  const alert = await screen.findByRole("alert");
  expect(alert).toHaveTextContent("Could not load the workspace");
  expect(alert).toHaveTextContent("Something went wrong on our side");
  expect(screen.getByRole("region", { name: "Stream status" })).toBeInTheDocument();

  fetchMock.mockImplementation(async () => jsonResponse(WORKSPACE));
  within(alert).getByRole("button", { name: "Try again" }).click();
  expect(await screen.findByText("twitch.tv/troublecouple")).toBeInTheDocument();
});
