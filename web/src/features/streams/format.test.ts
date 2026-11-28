import { durf, fd, ft, isoD, monthGrid, rel, until, zoned } from "./format";

const NOW = new Date("2026-11-28T13:50:00Z"); // 14:50 in Amsterdam

test("times and dates are shown in Amsterdam time, whatever the browser's zone", () => {
  const d = new Date("2026-12-03T19:00:00Z");
  expect(ft(d)).toBe("20:00");
  expect(fd(d)).toBe("Thu 3 Dec");
  expect(isoD(d)).toBe("2026-12-03");
  expect(zoned(new Date("2027-07-15T18:00:00Z")).hour).toBe(20);
});

test("relative days follow the prototype", () => {
  expect(rel(new Date("2026-11-28T19:00:00Z"), NOW)).toBe("Today");
  expect(rel(new Date("2026-11-29T19:00:00Z"), NOW)).toBe("Tomorrow");
  expect(rel(new Date("2026-11-27T19:00:00Z"), NOW)).toBe("Yesterday");
  expect(rel(new Date("2026-11-25T19:00:00Z"), NOW)).toBe("3 days ago");
  expect(rel(new Date("2026-12-03T19:00:00Z"), NOW)).toBe("Thu 3 Dec");
});

test("countdown and length", () => {
  expect(until(new Date("2026-11-28T19:00:00Z"), NOW)).toBe("5h 10m");
  expect(until(new Date("2026-12-01T19:00:00Z"), NOW)).toBe("3d 5h");
  expect(durf(180)).toBe("3h");
  expect(durf(90)).toBe("1h 30m");
});

test("the month grid starts on Monday and covers whole weeks", () => {
  const grid = monthGrid(2026, 11); // December 2026 starts on a Tuesday
  expect(grid[0]).toBe("2026-11-30");
  expect(grid).toHaveLength(35);
  expect(grid.at(-1)).toBe("2027-01-03");
});
