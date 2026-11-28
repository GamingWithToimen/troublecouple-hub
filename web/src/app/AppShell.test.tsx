import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { SESSION, renderWithProviders, signedIn, signedOut } from "../test/render";
import { AppRoutes } from "./router";

beforeEach(() => {
  signedIn();
});
afterEach(() => vi.unstubAllGlobals());

const renderAt = (path: string) => renderWithProviders(<AppRoutes />, { path, session: SESSION });

const frame = () => document.querySelector(".app");

test("sidebar has the prototype's groups and pages; the active page is marked", () => {
  renderAt("/streams");
  const nav = screen.getByRole("navigation", { name: "Main navigation" });
  for (const group of ["Broadcast", "Community", "Insights"]) expect(within(nav).getByText(group, { selector: ".grp" })).toBeInTheDocument();
  for (const page of ["Overview", "Stream Management", "Content & Clips", "Community", "Discord", "Gaming Sessions", "Analytics", "Settings"]) {
    expect(within(nav).getByRole("link", { name: page })).toBeInTheDocument();
  }
  expect(within(nav).getByRole("link", { name: "Stream Management" })).toHaveAttribute("aria-current", "page");
  expect(within(nav).getByRole("link", { name: "Stream Management" })).toHaveClass("ni", "on");
});

test.each([
  ["/", "Overview", "TroubleCouple Hub"],
  ["/clips", "Content & Clips", "Content & Clips · TroubleCouple Hub"],
  ["/settings/integrations", "Settings", "Settings · TroubleCouple Hub"],
  ["/design-system", "Design system", "Design system · TroubleCouple Hub"],
])("%s shows the page title in the top bar and the tab", (path, h1, title) => {
  renderAt(path);
  expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(h1);
  expect(document.title).toBe(title);
});

test("navigating with the sidebar changes the page", async () => {
  renderAt("/");
  await userEvent.click(screen.getByRole("link", { name: "Gaming Sessions" }));
  expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Gaming Sessions");
});

test("collapse switches to the icon rail and is remembered", async () => {
  const { unmount } = renderAt("/");
  await userEvent.click(screen.getByRole("button", { name: "Collapse sidebar" }));
  expect(frame()).toHaveClass("collapsed");
  unmount();

  renderAt("/");
  expect(frame()).toHaveClass("collapsed");
  await userEvent.click(screen.getByRole("button", { name: "Expand sidebar" }));
  expect(frame()).not.toHaveClass("collapsed");
});

test("the phone drawer opens from the menu button and More, and closes on the scrim or after navigating", async () => {
  renderAt("/");
  await userEvent.click(screen.getByRole("button", { name: "Open menu" }));
  expect(frame()).toHaveClass("navopen");
  await userEvent.click(screen.getByTestId("scrim"));
  expect(frame()).not.toHaveClass("navopen");

  const tabbar = screen.getByRole("navigation", { name: "Mobile navigation" });
  await userEvent.click(within(tabbar).getByRole("button", { name: "More" }));
  expect(frame()).toHaveClass("navopen");
  await userEvent.click(within(screen.getByRole("navigation", { name: "Main navigation" })).getByRole("link", { name: "Analytics" }));
  expect(frame()).not.toHaveClass("navopen");
});

test("mobile tab bar: Home, Streams, Create, Sessions, More", () => {
  renderAt("/sessions");
  const tabbar = screen.getByRole("navigation", { name: "Mobile navigation" });
  expect(within(tabbar).getByRole("link", { name: "Home" })).toBeInTheDocument();
  expect(within(tabbar).getByRole("link", { name: "Streams" })).toBeInTheDocument();
  expect(within(tabbar).getByRole("button", { name: "Create" })).toBeInTheDocument();
  expect(within(tabbar).getByRole("link", { name: "Sessions" })).toHaveClass("on");
  expect(within(tabbar).getByRole("button", { name: "More" })).toBeInTheDocument();
});

test("integration pills link to Settings → Integrations and say nothing is connected yet", () => {
  renderAt("/");
  const pills = screen.getByLabelText("Integration status");
  expect(within(pills).getByRole("link", { name: /Twitch/ })).toHaveAttribute("href", "/settings/integrations");
  expect(within(pills).getAllByText("Not connected")).toHaveLength(2);
});

test("account menu follows decision D2c: one shared account, no Switch account", async () => {
  renderAt("/");
  await userEvent.click(screen.getByRole("button", { name: "Account menu" }));
  const menu = screen.getByRole("menu");
  expect(within(menu).queryByText("Switch account")).not.toBeInTheDocument();
  expect(within(menu).getByRole("menuitem", { name: /Settings/ })).toBeInTheDocument();
  expect(within(menu).getByRole("menuitem", { name: /Design system/ })).toBeInTheDocument();
  expect(within(menu).getByRole("menuitem", { name: /Sign out/ })).toBeInTheDocument();
});

test("the Create menu offers the four quick actions", async () => {
  renderAt("/");
  await userEvent.click(within(screen.getByRole("banner")).getByRole("button", { name: "Create" }));
  const menu = screen.getByRole("menu");
  for (const item of ["Schedule a stream", "Plan a gaming session", "Post Discord announcement", "Review new clips"]) {
    expect(within(menu).getByRole("menuitem", { name: new RegExp(item) })).toBeInTheDocument();
  }
});

test("unknown addresses show a not-found page inside the shell", () => {
  renderAt("/does-not-exist");
  expect(screen.getByRole("heading", { level: 1, name: "Page not found" })).toBeInTheDocument();
  expect(screen.getByRole("link", { name: "Go to the overview" })).toHaveAttribute("href", "/");
  expect(screen.getByRole("navigation", { name: "Main navigation" })).toBeInTheDocument();
});

test("sign-in lives outside the shell", async () => {
  signedOut();
  renderWithProviders(<AppRoutes />, { path: "/sign-in" });
  expect(await screen.findByRole("link", { name: /Continue with Twitch/ })).toBeInTheDocument();
  expect(screen.queryByRole("navigation", { name: "Main navigation" })).not.toBeInTheDocument();
});
