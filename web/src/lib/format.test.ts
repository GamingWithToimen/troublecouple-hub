import { compact, dayLabel, relativeDay, shortTime, thousands } from "./format";

const now = new Date(2026, 10, 28, 14, 50);

test("thousands uses en-US grouping like the prototype", () => {
  expect(thousands(8412)).toBe("8,412");
  expect(thousands(204.6)).toBe("205");
});

test("compact: 1,000 → 1K, 1,260 → 1.3K, 18,420 → 18K", () => {
  expect(compact(999)).toBe("999");
  expect(compact(1000)).toBe("1K");
  expect(compact(1260)).toBe("1.3K");
  expect(compact(18420)).toBe("18K");
});

test("day and time labels", () => {
  expect(dayLabel(new Date(2026, 11, 4, 21))).toBe("Fri 4 Dec");
  expect(shortTime(new Date(2026, 11, 4, 21, 5))).toBe("21:05");
});

test("relative day: Today, Tomorrow, Yesterday, n days ago, else the date", () => {
  expect(relativeDay(new Date(2026, 10, 28, 23), now)).toBe("Today");
  expect(relativeDay(new Date(2026, 10, 29, 1), now)).toBe("Tomorrow");
  expect(relativeDay(new Date(2026, 10, 27, 9), now)).toBe("Yesterday");
  expect(relativeDay(new Date(2026, 10, 24), now)).toBe("4 days ago");
  expect(relativeDay(new Date(2026, 10, 21, 21, 14), now)).toBe("Sat 21 Nov");
});
