// Display formats from the prototype (design-analysis.md): 8,412 · 8.4K · Sat 28 Nov · 20:00.

const DAYS = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
const MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
const pad = (n: number) => String(n).padStart(2, "0");

export const thousands = (n: number) => Math.round(n).toLocaleString("en-US");

export const compact = (n: number) =>
  n >= 10000 ? `${Math.round(n / 1000)}K` : n >= 1000 ? `${(n / 1000).toFixed(1).replace(/\.0$/, "")}K` : String(Math.round(n));

export const dayLabel = (d: Date) => `${DAYS[d.getDay()]} ${d.getDate()} ${MONTHS[d.getMonth()]}`;

export const shortTime = (d: Date) => `${pad(d.getHours())}:${pad(d.getMinutes())}`;

export const monthShort = (d: Date) => MONTHS[d.getMonth()] ?? "";

export function relativeDay(d: Date, now: Date): string {
  const startOf = (x: Date) => new Date(x.getFullYear(), x.getMonth(), x.getDate()).getTime();
  const n = Math.round((startOf(d) - startOf(now)) / 864e5);
  if (n === 0) return "Today";
  if (n === 1) return "Tomorrow";
  if (n === -1) return "Yesterday";
  if (n < -1 && n > -7) return `${-n} days ago`;
  return dayLabel(d);
}
