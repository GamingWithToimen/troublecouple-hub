import { render, screen } from "@testing-library/react";
import { PreferencesProvider } from "../hooks/usePreferences";
import { signedIn } from "../test/render";
import { App } from "./App";

afterEach(() => vi.unstubAllGlobals());

test("renders the shell with the hub name once the session is known", async () => {
  signedIn();
  render(
    <PreferencesProvider>
      <App />
    </PreferencesProvider>,
  );
  expect(await screen.findByText("TroubleCouple", { selector: ".bname" })).toBeInTheDocument();
});
