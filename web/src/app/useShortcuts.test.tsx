import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useLocation } from "react-router";
import { SESSION, renderWithProviders } from "../test/render";
import { useShortcuts } from "./useShortcuts";

function Page({ modal }: { modal?: boolean }) {
  useShortcuts();
  const l = useLocation();
  return (
    <>
      <input type="search" data-global-search aria-label="Search" />
      <textarea aria-label="Notes" />
      <div contentEditable suppressContentEditableWarning data-testid="rich" tabIndex={0}>
        x
      </div>
      {modal && <div role="dialog" aria-modal="true" />}
      <p data-testid="where">{l.pathname + l.search}</p>
    </>
  );
}
const open = (modal?: boolean) => renderWithProviders(<Page modal={modal} />, { session: SESSION });

test("/ focuses the search without typing a slash", async () => {
  open();
  await userEvent.keyboard("/");
  expect(screen.getByRole("searchbox")).toHaveFocus();
  expect(screen.getByRole("searchbox")).toHaveValue("");
});

test.each([
  ["s", "/streams?new=1"],
  ["S", "/streams?new=1"],
  ["g", "/sessions?new=1"],
  ["G", "/sessions?new=1"],
])("%s opens its form", async (key, where) => {
  open();
  await userEvent.keyboard(key);
  expect(screen.getByTestId("where")).toHaveTextContent(where);
});

test("nothing happens while typing", async () => {
  open();
  await userEvent.type(screen.getByRole("textbox", { name: "Notes" }), "sg/");
  expect(screen.getByRole("textbox", { name: "Notes" })).toHaveValue("sg/");
  expect(screen.getByTestId("where")).toHaveTextContent(/^\/$/);
});

test("nothing happens in an editable element", async () => {
  open();
  const rich = screen.getByTestId("rich");
  Object.defineProperty(rich, "isContentEditable", { value: true });
  rich.focus();
  await userEvent.keyboard("s");
  expect(screen.getByTestId("where")).toHaveTextContent(/^\/$/);
});

test.each(["{Control>}s{/Control}", "{Alt>}s{/Alt}", "{Meta>}s{/Meta}"])("%s is left to the browser", async (keys) => {
  open();
  await userEvent.keyboard(keys);
  expect(screen.getByTestId("where")).toHaveTextContent(/^\/$/);
});

test("nothing happens with a modal open", async () => {
  open(true);
  await userEvent.keyboard("sg/");
  expect(screen.getByTestId("where")).toHaveTextContent(/^\/$/);
  expect(screen.getByRole("searchbox", { hidden: true })).not.toHaveFocus();
});
