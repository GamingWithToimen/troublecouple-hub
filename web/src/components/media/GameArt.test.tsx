import { render } from "@testing-library/react";
import { GameArt } from "./GameArt";

const markup = (game: string, seed: number) => render(<GameArt game={game} seed={seed} />).container.innerHTML.replace(/id="[^"]+"|url\(#[^)]+\)/g, "");

test("is deterministic: same game and seed give the same art", () => {
  expect(markup("Valorant", 12)).toBe(markup("Valorant", 12));
});

test("different seeds give different compositions", () => {
  expect(markup("Valorant", 12)).not.toBe(markup("Valorant", 13));
});

test("uses the game's colours and falls back to Variety for unknown games", () => {
  const { container } = render(<GameArt game="Phasmophobia" seed={1} />);
  expect(container.querySelector("stop")).toHaveAttribute("stop-color", "#2dd4bf");
  const unknown = render(<GameArt game="Some New Game" seed={1} />);
  expect(unknown.container.querySelector("stop")).toHaveAttribute("stop-color", "#8b5cf6");
});

test("is decorative", () => {
  const { container } = render(<GameArt game="Minecraft" seed={3} />);
  expect(container.querySelector("svg")).toHaveAttribute("aria-hidden", "true");
});
