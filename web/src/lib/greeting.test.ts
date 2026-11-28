import { greeting } from "./greeting";

test("greets by the hour in the workspace time zone", () => {
  // 13:50 UTC on 28 Nov is 14:50 in Amsterdam
  expect(greeting(new Date("2026-11-28T13:50:00Z"), "Europe/Amsterdam")).toBe("Good afternoon");
  expect(greeting(new Date("2026-11-28T07:00:00Z"), "Europe/Amsterdam")).toBe("Good morning");
  expect(greeting(new Date("2026-11-28T18:30:00Z"), "Europe/Amsterdam")).toBe("Good evening");
  // 02:00 at night still says evening, like a streamer would expect
  expect(greeting(new Date("2026-11-28T01:00:00Z"), "Europe/Amsterdam")).toBe("Good evening");
});
