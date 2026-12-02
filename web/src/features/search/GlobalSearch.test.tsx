import { fireEvent, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useLocation } from "react-router";
import { SESSION, jsonResponse, renderWithProviders } from "../../test/render";
import { GlobalSearch } from "./GlobalSearch";

afterEach(() => vi.unstubAllGlobals());

const STREAM = { kind: "stream", icon: "radio", label: "Clip show", sub: "Stream", link: "/streams?stream=s1" };
const MEMBER = { kind: "member", icon: "user", label: "clipper", sub: "Member", link: "/community?member=m1" };

function Where() {
  const l = useLocation();
  return <p data-testid="where">{l.pathname + l.search}</p>;
}

function open(answer: (q: string) => Promise<Response> | Response) {
  const fetcher = vi.fn((input: RequestInfo | URL) => Promise.resolve(answer(new URL(String(input), "http://x").searchParams.get("q") ?? "")));
  vi.stubGlobal("fetch", fetcher);
  renderWithProviders(
    <>
      <GlobalSearch />
      <Where />
    </>,
    { session: SESSION },
  );
  return { fetcher, field: screen.getByRole("combobox", { name: "Search" }) };
}

test("pages come first, then the server's results; typing asks once", async () => {
  const { fetcher, field } = open(() => jsonResponse([STREAM, MEMBER]));
  await userEvent.type(field, "clip");
  await screen.findByRole("option", { name: /clipper/ });
  expect(screen.getAllByRole("option").map((o) => o.textContent)).toEqual(["Content & ClipsPage", "Clip showStream", "clipperMember"]);
  expect(fetcher).toHaveBeenCalledTimes(1);
});

test("at most eight results in total", async () => {
  const { field } = open(() => jsonResponse(Array.from({ length: 8 }, (_, i) => ({ ...STREAM, label: `Clip ${i}`, link: `/streams?stream=${i}` }))));
  await userEvent.type(field, "clip");
  await screen.findByRole("option", { name: /Clip 0/ });
  expect(screen.getAllByRole("option")).toHaveLength(8);
});

test("Enter opens the first result and clears the field", async () => {
  const { field } = open(() => jsonResponse([STREAM]));
  await userEvent.type(field, "show");
  await screen.findByRole("option", { name: /Clip show/ });
  await userEvent.keyboard("{Enter}");
  expect(screen.getByTestId("where")).toHaveTextContent("/streams?stream=s1");
  expect(field).toHaveValue("");
  expect(screen.queryByRole("option")).toBeNull();
});

test("Enter before the answer arrives does not open a stale result", async () => {
  const { field } = open((q) => (q === "show" ? jsonResponse([STREAM]) : new Promise<Response>(() => {})));
  await userEvent.type(field, "show");
  await screen.findByRole("option", { name: /Clip show/ });
  await userEvent.type(field, "x");
  await userEvent.keyboard("{Enter}");
  expect(screen.getByTestId("where")).toHaveTextContent(/^\/$/);
});

test("arrow keys move the selection", async () => {
  const { field } = open(() => jsonResponse([STREAM, MEMBER]));
  await userEvent.type(field, "how");
  await screen.findByRole("option", { name: /clipper/ });
  await userEvent.keyboard("{ArrowDown}{Enter}");
  expect(screen.getByTestId("where")).toHaveTextContent("/community?member=m1");
});

test("Escape closes the list and leaves the field", async () => {
  const { field } = open(() => jsonResponse([STREAM]));
  await userEvent.type(field, "show");
  await screen.findByRole("option", { name: /Clip show/ });
  await userEvent.keyboard("{Escape}");
  expect(screen.queryByRole("option")).toBeNull();
  expect(field).not.toHaveFocus();
});

test("nothing found says so", async () => {
  const { field } = open(() => jsonResponse([]));
  await userEvent.type(field, "zzz");
  expect(await screen.findByText('Nothing found for "zzz"')).toBeInTheDocument();
  expect(screen.getByText("Try a game, a stream title or a member name.")).toBeInTheDocument();
});

test("a failed search says so instead of claiming nothing exists", async () => {
  const { field } = open(() => jsonResponse({ status: 500, title: "Oops" }, 500));
  await userEvent.type(field, "zzz");
  expect(await screen.findByText("Search is not available right now")).toBeInTheDocument();
});

test("a slow older answer never replaces a newer one", async () => {
  let slow: (r: Response) => void = () => {};
  const { field } = open((q) => (q === "old" ? new Promise<Response>((r) => (slow = r)) : jsonResponse([MEMBER])));
  fireEvent.change(field, { target: { value: "old" } });
  await waitFor(() => expect(fetch).toHaveBeenCalledTimes(1));
  fireEvent.change(field, { target: { value: "new" } });
  await screen.findByRole("option", { name: /clipper/ });
  slow(jsonResponse([STREAM]));
  await new Promise((r) => setTimeout(r, 50));
  expect(screen.queryByRole("option", { name: /Clip show/ })).toBeNull();
});
