import { useId, type ReactElement } from "react";

// Generated "game art" from the prototype: colours and a motif per game, composed with a seeded RNG.
const GAMES: Record<string, { c: [string, string]; m: Motif }> = {
  "It Takes Two": { c: ["#ff6b9a", "#5b21b6"], m: "heart" },
  "Lethal Company": { c: ["#fb923c", "#2a1205"], m: "tri" },
  Valorant: { c: ["#ff4d5e", "#1a1430"], m: "shard" },
  Phasmophobia: { c: ["#2dd4bf", "#071423"], m: "moon" },
  Minecraft: { c: ["#4ade80", "#0f3b2a"], m: "block" },
  "Helldivers 2": { c: ["#fbbf24", "#17130c"], m: "star" },
  "Baldur's Gate 3": { c: ["#c084fc", "#160b2e"], m: "dice" },
  "Just Chatting": { c: ["#a78bfa", "#141238"], m: "bubble" },
  "Jackbox Party Pack": { c: ["#f472b6", "#25205e"], m: "ring" },
  "Rocket League": { c: ["#38bdf8", "#0b1740"], m: "ring" },
};
const VARIETY = { c: ["#8b5cf6", "#0c4a6e"] as [string, string], m: "bubble" as Motif };

type Motif = "heart" | "tri" | "shard" | "moon" | "block" | "star" | "dice" | "bubble" | "ring";

function Shape({ m, x, y, z, o, r }: { m: Motif; x: number; y: number; z: number; o: number | string; r: number }): ReactElement {
  const t = { transform: `translate(${x.toFixed(1)} ${y.toFixed(1)}) rotate(${r.toFixed(0)}) scale(${z.toFixed(1)})`, opacity: o };
  switch (m) {
    case "heart":
      return <path {...t} d="M0 .35C-.15.2-.55-.05-.55-.32-.55-.52-.4-.65-.25-.65-.12-.65-.03-.57 0-.48.03-.57.12-.65.25-.65.4-.65.55-.52.55-.32.55-.05.15.2 0 .35z" />;
    case "tri":
      return <polygon {...t} points="0,-.6 .52,.3 -.52,.3" />;
    case "shard":
      return <polygon {...t} points="0,-.7 .18,0 0,.7 -.1,0" />;
    case "moon":
      return <path {...t} d="M.2-.5A.5.5 0 1 0 .2.5.4.4 0 1 1 .2-.5z" />;
    case "block":
      return <rect {...t} transform={t.transform.replace(/rotate\(-?\d+\)/, "rotate(0)")} x="-.35" y="-.35" width=".7" height=".7" rx=".04" />;
    case "star":
      return <polygon {...t} points="0,-.5 .12,-.16 .48,-.15 .19,.06 .29,.4 0,.2 -.29,.4 -.19,.06 -.48,-.15 -.12,-.16" />;
    case "dice":
      return (
        <g {...t}>
          <rect x="-.35" y="-.35" width=".7" height=".7" rx=".14" />
        </g>
      );
    case "bubble":
      return <path {...t} d="M-.45-.3h.9a.1.1 0 0 1 .1.1v.4a.1.1 0 0 1-.1.1H-.1L-.3.5V.3h-.15a.1.1 0 0 1-.1-.1v-.4a.1.1 0 0 1 .1-.1z" />;
    default:
      return <circle {...t} r=".4" fill="none" stroke="#fff" strokeWidth=".1" />;
  }
}

/** The prototype seeded RNG (Park–Miller), as a pure function of game and seed. */
function compose(game: string, seed: number) {
  let s = ((seed * 9301 + game.length * 49297) % 2147483646) + 1;
  const r = () => (s = (s * 16807) % 2147483647) / 2147483647;
  const shapes = Array.from({ length: 9 }, () => ({ x: r() * 320, y: r() * 180, z: 24 + r() * 80, o: (0.06 + r() * 0.2).toFixed(2), r: r() * 360 }));
  return { shapes, hx: 190 + r() * 80, hy: 70 + r() * 30 };
}

/** Deterministic thumbnail art for a game (same input, same picture), used where there is no real image. */
export function GameArt({ game, seed = 1 }: { game: string; seed?: number }) {
  const id = useId().replace(/:/g, "");
  const a = GAMES[game] ?? VARIETY;
  const { shapes, hx, hy } = compose(game, seed);

  return (
    <svg viewBox="0 0 320 180" preserveAspectRatio="xMidYMid slice" aria-hidden="true">
      <defs>
        <linearGradient id={`${id}l`} x1="0" y1="0" x2="1" y2="1">
          <stop offset="0" stopColor={a.c[0]} />
          <stop offset="1" stopColor={a.c[1]} />
        </linearGradient>
        <radialGradient id={`${id}r`} cx=".78" cy=".15" r=".75">
          <stop offset="0" stopColor="#fff" stopOpacity=".38" />
          <stop offset="1" stopColor="#fff" stopOpacity="0" />
        </radialGradient>
      </defs>
      <rect width="320" height="180" fill={`url(#${id}l)`} />
      <rect width="320" height="180" fill={`url(#${id}r)`} />
      <g fill="#fff">
        {shapes.map((p, i) => (
          <Shape key={i} m={a.m} {...p} />
        ))}
      </g>
      <g fill="#000" opacity=".22">
        <Shape m={a.m} x={hx + 8} y={hy + 10} z={120} o={1} r={-8} />
      </g>
      <g fill="#fff" opacity=".9">
        <Shape m={a.m} x={hx} y={hy} z={120} o={1} r={-8} />
      </g>
      <rect y="80" width="320" height="100" fill="url(#shade)" />
    </svg>
  );
}
