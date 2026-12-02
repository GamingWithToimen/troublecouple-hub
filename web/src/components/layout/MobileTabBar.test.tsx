import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useLocation } from "react-router";
import { SESSION, renderWithProviders, signedIn } from "../../test/render";
import { MobileTabBar } from "./MobileTabBar";
import { TopBar } from "./TopBar";

afterEach(() => vi.unstubAllGlobals());

function Where() {
  const l = useLocation();
  return <p data-testid="where">{l.pathname + l.search}</p>;
}

const open = () => {
  signedIn();
  renderWithProviders(
    <>
      <MobileTabBar onOpenNav={() => {}} />
      <Where />
    </>,
    { path: "/analytics", session: SESSION },
  );
};

test.each([
  ["Schedule a stream", "/streams?new=1"],
  ["Plan a gaming session", "/sessions?new=1"],
  ["Create community event", "/community?event=new"],
  ["Post Discord announcement", "/analytics?announce=1"],
  ["Review new clips", "/clips"],
])("%s on the phone opens %s", async (label, where) => {
  open();
  await userEvent.click(screen.getByRole("button", { name: "Create" }));
  await userEvent.click(screen.getByRole("menuitem", { name: label }));
  expect(screen.getByTestId("where")).toHaveTextContent(where);
});

test("phone and desktop offer the same actions", async () => {
  open();
  await userEvent.click(screen.getByRole("button", { name: "Create" }));
  const phone = screen.getAllByRole("menuitem").map((m) => m.textContent);
  document.body.innerHTML = "";
  renderWithProviders(<TopBar title="x" onOpenNav={() => {}} />, { session: SESSION });
  await userEvent.click(screen.getByRole("button", { name: "Create" }));
  expect(within(screen.getByRole("menu")).getAllByRole("menuitem").map((m) => m.textContent?.replace(/[SG]$/, ""))).toEqual(phone);
});
