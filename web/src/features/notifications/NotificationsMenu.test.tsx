import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { SESSION, jsonResponse, renderWithProviders, signedIn } from "../../test/render";
import { NotificationsMenu } from "./NotificationsMenu";
import { useLocation } from "react-router";

afterEach(() => vi.unstubAllGlobals());

const ITEM = {
  id: "n1",
  type: "new_clip",
  icon: "scissors",
  title: [
    { text: "pixelpanda_", bold: true },
    { text: ' created a clip: "<i>x</i>"', bold: false },
  ],
  link: "/clips",
  createdAt: new Date().toISOString(),
  unread: true,
};

function stub(items: unknown[], unread: number) {
  let read = false;
  const fetcher = vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    if (url.includes("read-all") && init?.method === "POST") {
      read = true;
      return Promise.resolve(new Response(null, { status: 204 }));
    }
    return Promise.resolve(jsonResponse({ items, page: 1, totalPages: 1, unread: read ? 0 : unread }));
  });
  vi.stubGlobal("fetch", fetcher);
  return fetcher;
}

function Where() {
  return <output>{useLocation().pathname}</output>;
}

const renderMenu = () =>
  renderWithProviders(
    <>
      <NotificationsMenu />
      <Where />
    </>,
    { path: "/", session: SESSION },
  );

test("no dot and the empty state without notifications", async () => {
  signedIn();
  stub([], 0);
  renderMenu();
  await userEvent.click(screen.getByRole("button", { name: "Notifications" }));
  expect(await screen.findByText("You're all caught up.")).toBeInTheDocument();
  expect(document.querySelector(".dot")).toBeNull();
});

test("unread notifications show the dot; names are bold and markup stays text", async () => {
  stub([ITEM], 1);
  renderMenu();
  await waitFor(() => expect(document.querySelector(".dot")).not.toBeNull());
  await userEvent.click(screen.getByRole("button", { name: "Notifications, 1 unread" }));
  const item = screen.getByText("pixelpanda_").closest(".nitem") as HTMLElement;
  expect(item).toHaveClass("unread");
  expect(screen.getByText("pixelpanda_").tagName).toBe("B");
  expect(within(item).getByText(/<i>x<\/i>/)).toBeInTheDocument();
});

test("Mark all as read clears the dot and keeps the menu open", async () => {
  const fetcher = stub([ITEM], 1);
  renderMenu();
  await userEvent.click(await screen.findByRole("button", { name: "Notifications, 1 unread" }));
  await userEvent.click(screen.getByRole("button", { name: "Mark all as read" }));
  await waitFor(() => expect(document.querySelector(".dot")).toBeNull());
  expect(screen.getByText("pixelpanda_")).toBeInTheDocument();
  expect(fetcher.mock.calls.some(([u]) => String(u) === "/api/notifications/read-all")).toBe(true);
});

test("an item opens its page and closes the menu", async () => {
  stub([ITEM], 1);
  renderMenu();
  await userEvent.click(await screen.findByRole("button", { name: "Notifications, 1 unread" }));
  await userEvent.click(screen.getByText("pixelpanda_"));
  expect(screen.getByRole("status")).toHaveTextContent("/clips");
  expect(screen.queryByText("pixelpanda_")).toBeNull();
});

test("a failed load never claims there is nothing", async () => {
  vi.stubGlobal("fetch", vi.fn(() => Promise.resolve(jsonResponse({ status: 500, title: "Oops" }, 500))));
  renderMenu();
  await userEvent.click(screen.getByRole("button", { name: "Notifications" }));
  expect(await screen.findByText("Could not load your notifications.")).toBeInTheDocument();
  expect(screen.queryByText("You're all caught up.")).toBeNull();
});

test("while loading the list says so", async () => {
  vi.stubGlobal("fetch", vi.fn(() => new Promise(() => {})));
  renderMenu();
  await userEvent.click(screen.getByRole("button", { name: "Notifications" }));
  expect(screen.getByText("Loading notifications…")).toBeInTheDocument();
  expect(screen.queryByText("You're all caught up.")).toBeNull();
});
