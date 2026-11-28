import { render, screen } from "@testing-library/react";
import { PreferencesProvider } from "../hooks/usePreferences";
import { App } from "./App";

test("renders the shell with the hub name", () => {
  render(
    <PreferencesProvider>
      <App />
    </PreferencesProvider>,
  );
  expect(screen.getByText("TroubleCouple", { selector: ".bname" })).toBeInTheDocument();
});
