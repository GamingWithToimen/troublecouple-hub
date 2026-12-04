import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ToastProvider } from "../../components/ui/Toast";
import { DesignSystemPage } from "./DesignSystemPage";

const renderPage = () =>
  render(
    <ToastProvider>
      <DesignSystemPage />
    </ToastProvider>,
  );

const SECTIONS = [
  "Colour",
  "Typography",
  "Spacing & radius",
  "Buttons",
  "Inputs",
  "Dropdowns & tabs",
  "Badges",
  "Cards",
  "Modals, tooltips & toasts",
  "Empty, loading & error",
  "Integration states",
  "Responsive",
  "Component inventory",
  "Review notes",
];

test("has the 14 sections of the prototype, each reachable from the section nav", () => {
  renderPage();
  const nav = screen.getByRole("navigation", { name: "Design system sections" });
  for (const title of SECTIONS) {
    expect(screen.getByRole("heading", { level: 3, name: title })).toBeInTheDocument();
    expect(within(nav).getByRole("link", { name: title })).toBeInTheDocument();
  }
});

test("shows every colour token with its value", () => {
  renderPage();
  for (const value of ["#08080c", "#8b5cf6", "#f43f5e", "#5865f2", "#9146ff"]) {
    expect(screen.getAllByText(new RegExp(value)).length).toBeGreaterThan(0);
  }
});

test("demo controls work: stepper, tabs, click to load and toasts", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
  renderPage();

  await user.click(screen.getByRole("button", { name: "More" }));
  expect(screen.getByRole("status", { name: "Stepper" })).toHaveTextContent("5");

  await user.click(screen.getByRole("tab", { name: /^Past sessions,\s?5$/ }));
  expect(screen.getByRole("tab", { name: /^Past sessions,\s?5$/ })).toHaveAttribute("aria-selected", "true");

  const load = screen.getByRole("button", { name: "Click to load" });
  await user.click(load);
  expect(load).toHaveClass("loading");
  vi.advanceTimersByTime(1500);
  await vi.waitFor(() => expect(load).not.toHaveClass("loading"));

  await user.click(screen.getByRole("button", { name: "Success toast" }));
  expect(screen.getByText("Stream scheduled")).toBeInTheDocument();
  vi.useRealTimers();
});

test("the clip card follows decision D5: views and views in the first 24 h, no likes", () => {
  renderPage();
  expect(screen.getByText("Tijme falls off the same ledge four times in a row")).toBeInTheDocument();
  expect(screen.getByText(/in first 24 h/)).toBeInTheDocument();
  expect(screen.queryByText(/eng\./)).not.toBeInTheDocument();
});

test("integration states show all four states with their actions", () => {
  renderPage();
  const section = screen.getByRole("heading", { level: 3, name: "Integration states" }).closest("section");
  if (!section) throw new Error("section missing");
  const s = within(section);
  expect(s.getAllByText("Connected").length).toBeGreaterThan(0);
  expect(s.getByRole("button", { name: "Connect Discord" })).toBeInTheDocument();
  expect(s.getByRole("button", { name: "Reconnect" })).toBeInTheDocument();
  expect(s.getByRole("button", { name: "Coming soon" })).toBeDisabled();
  expect(s.getByText("Twitch is not connected")).toBeInTheDocument();
});
