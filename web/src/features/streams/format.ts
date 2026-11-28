// Date helpers in workspace time (Europe/Amsterdam), mirroring the prototype's ft / fd / rel / until / durf.
export const TIME_ZONE = "Europe/Amsterdam";

const DAYS = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
export const DAY_LONG = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
const MON = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
export const MONTH_LONG = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

const parts = new Intl.DateTimeFormat("en-GB", {
  timeZone: TIME_ZONE,
  year: "numeric",
  month: "numeric",
  day: "numeric",
  hour: "numeric",
  minute: "numeric",
  hourCycle: "h23",
});

export interface Zoned {
  year: number;
  month: number; // 0-11
  day: number;
  hour: number;
  minute: number;
  weekday: number; // 0 = Sunday
}

/** The wall-clock parts of an instant in Amsterdam. */
export function zoned(d: Date): Zoned {
  const p = Object.fromEntries(parts.formatToParts(d).map((x) => [x.type, x.value]));
  const year = Number(p.year);
  const month = Number(p.month) - 1;
  const day = Number(p.day);
  return { year, month, day, hour: Number(p.hour), minute: Number(p.minute), weekday: new Date(Date.UTC(year, month, day)).getUTCDay() };
}

const p2 = (n: number) => String(n).padStart(2, "0");

export const ft = (d: Date) => {
  const z = zoned(d);
  return `${p2(z.hour)}:${p2(z.minute)}`;
};

export const fd = (d: Date) => {
  const z = zoned(d);
  return `${DAYS[z.weekday]} ${z.day} ${MON[z.month]}`;
};

export const isoD = (d: Date) => {
  const z = zoned(d);
  return `${z.year}-${p2(z.month + 1)}-${p2(z.day)}`;
};

/** Days between two yyyy-mm-dd strings. */
const dayDiff = (a: string, b: string) => Math.round((Date.parse(`${a}T00:00:00Z`) - Date.parse(`${b}T00:00:00Z`)) / 864e5);

export const rel = (d: Date, now: Date = new Date()) => {
  const n = dayDiff(isoD(d), isoD(now));
  if (n === 0) return "Today";
  if (n === 1) return "Tomorrow";
  if (n === -1) return "Yesterday";
  if (n < -1 && n > -7) return `${-n} days ago`;
  return fd(d);
};

export const until = (d: Date, now: Date = new Date()) => {
  const m = Math.max(0, Math.round((d.getTime() - now.getTime()) / 6e4));
  const h = Math.floor(m / 60);
  return h >= 24 ? `${Math.floor(h / 24)}d ${h % 24}h` : `${h}h ${m % 60}m`;
};

/** Whole minutes since an instant (a live stream's running time); never negative. */
export const minutesSince = (d: Date, now: Date = new Date()) => Math.max(0, Math.floor((now.getTime() - d.getTime()) / 6e4));

export const durf = (m: number) => `${Math.floor(m / 60)}h${m % 60 ? ` ${m % 60}m` : ""}`;

/** The calendar's days (yyyy-mm-dd), Monday first, whole weeks around the month. */
export function monthGrid(year: number, month: number): string[] {
  const first = new Date(Date.UTC(year, month, 1));
  const offset = (first.getUTCDay() + 6) % 7;
  const days = new Date(Date.UTC(year, month + 1, 0)).getUTCDate();
  const rows = Math.ceil((offset + days) / 7);
  return Array.from({ length: rows * 7 }, (_, i) => new Date(Date.UTC(year, month, 1 - offset + i)).toISOString().slice(0, 10));
}

/** "Thu 3 Dec" for a yyyy-mm-dd day. */
export const fdIso = (iso: string) => {
  const d = new Date(`${iso}T12:00:00Z`);
  return `${DAYS[d.getUTCDay()]} ${d.getUTCDate()} ${MON[d.getUTCMonth()]}`;
};
