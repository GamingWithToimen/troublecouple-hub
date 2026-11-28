import { cx } from "./cx";

/** Same hash as the prototype's hue(): stable colour per name. */
export function avatarHue(name: string): number {
  let h = 0;
  for (const c of name) h = (h * 31 + c.charCodeAt(0)) % 360;
  return h;
}

export const avatarBackground = (name: string) => {
  const h = avatarHue(name);
  return `linear-gradient(135deg,hsl(${h} 65% 55%),hsl(${(h + 40) % 360} 70% 38%))`;
};

const initial = (name: string) => name.replace(/[^A-Za-z0-9]/g, "").slice(0, 1).toUpperCase();

interface AvatarProps {
  name: string;
  size?: "xs" | "sm" | "md" | "lg";
  presence?: "on" | "idle" | "off";
  /** Fixed background, e.g. the account gradient; defaults to the hashed hue. */
  background?: string;
  initialOverride?: string;
}

export function Avatar({ name, size = "md", presence, background, initialOverride }: AvatarProps) {
  return (
    <span className={cx("av", size !== "md" && size)} style={{ background: background ?? avatarBackground(name) }} title={name}>
      {initialOverride ?? initial(name)}
      {presence && <span className={cx("st", presence !== "off" && presence)} />}
    </span>
  );
}

export function AvatarStack({ names, max = 5 }: { names: string[]; max?: number }) {
  return (
    <span className="avs">
      {names.slice(0, max).map((n) => (
        <Avatar key={n} name={n} size="xs" />
      ))}
      {names.length > max && <span className="av xs more">+{names.length - max}</span>}
    </span>
  );
}
