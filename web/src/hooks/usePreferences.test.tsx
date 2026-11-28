import { act, renderHook } from "@testing-library/react";
import type { ReactNode } from "react";
import { PreferencesProvider, usePreferences } from "./usePreferences";

const wrapper = ({ children }: { children: ReactNode }) => <PreferencesProvider>{children}</PreferencesProvider>;
const root = () => document.documentElement;

afterEach(() => {
  root().removeAttribute("data-accent");
  root().removeAttribute("data-bg");
  root().removeAttribute("data-density");
});

test("defaults match the prototype: purple, midnight, comfortable, expanded sidebar", () => {
  const { result } = renderHook(() => usePreferences(), { wrapper });

  expect(result.current.preferences).toEqual({ accent: "purple", theme: "midnight", density: "comfortable", sidebarCollapsed: false });
  expect(root().dataset.accent).toBeUndefined();
  expect(root().dataset.bg).toBeUndefined();
  expect(root().dataset.density).toBeUndefined();
});

test("accent, OLED and compact density set the attributes the tokens listen to", () => {
  const { result } = renderHook(() => usePreferences(), { wrapper });

  act(() => result.current.update({ accent: "cyan", theme: "oled", density: "compact" }));

  expect(root().dataset.accent).toBe("cyan");
  expect(root().dataset.bg).toBe("oled");
  expect(root().dataset.density).toBe("compact");
});

test("going back to the defaults removes the attributes again", () => {
  const { result } = renderHook(() => usePreferences(), { wrapper });

  act(() => result.current.update({ accent: "blue", theme: "oled", density: "compact" }));
  act(() => result.current.update({ accent: "purple", theme: "midnight", density: "comfortable" }));

  expect(root().dataset.accent).toBeUndefined();
  expect(root().dataset.bg).toBeUndefined();
  expect(root().dataset.density).toBeUndefined();
});

test("preferences survive a reload (local until Phase 2 stores them per user)", () => {
  const first = renderHook(() => usePreferences(), { wrapper });
  act(() => first.result.current.update({ accent: "magenta", sidebarCollapsed: true }));
  first.unmount();

  const second = renderHook(() => usePreferences(), { wrapper });

  expect(second.result.current.preferences.accent).toBe("magenta");
  expect(second.result.current.preferences.sidebarCollapsed).toBe(true);
});

test("corrupt or unknown stored values fall back to the defaults", () => {
  localStorage.setItem("tc-hub-preferences", JSON.stringify({ accent: "orange", theme: "light", density: 3 }));

  const { result } = renderHook(() => usePreferences(), { wrapper });

  expect(result.current.preferences).toEqual({ accent: "purple", theme: "midnight", density: "comfortable", sidebarCollapsed: false });
});
