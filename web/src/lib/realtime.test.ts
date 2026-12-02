import { QueryClient } from "@tanstack/react-query";
import { LIVE_KEY, applyRealtime, type LiveStats } from "./realtime";

test("liveStats updates the console numbers directly", () => {
  const client = new QueryClient();
  const stats: LiveStats = { live: true, streamId: "s1", title: "Live", categoryName: "Lethal Company", startedAt: "2026-11-28T13:38:00Z", viewers: 236, chatPerMinute: 48, followsThisStream: 12 };

  applyRealtime(client, "liveStats", stats);

  expect(client.getQueryData(LIVE_KEY)).toEqual(stats);
});

test("status and sync changes make the affected data refetch", () => {
  const client = new QueryClient();
  const invalidate = vi.spyOn(client, "invalidateQueries");

  applyRealtime(client, "liveStatusChanged");
  applyRealtime(client, "syncStatusChanged", { streamId: "s1" });

  expect(invalidate.mock.calls.map(([f]) => f?.queryKey)).toEqual([["live"], ["streams"], ["analytics"], ["streams"]]);
});

test("new clips make the clip lists refetch", () => {
  const client = new QueryClient();
  const invalidate = vi.spyOn(client, "invalidateQueries");

  applyRealtime(client, "clipsChanged", { added: 1, title: "Quota", creatorName: "pixelpanda_" });

  expect(invalidate.mock.calls.map(([f]) => f?.queryKey)).toEqual([["clips"]]);
});

test("a communityChanged message refreshes the page", () => {
  const client = new QueryClient();
  const invalidate = vi.spyOn(client, "invalidateQueries");

  applyRealtime(client, "communityChanged");

  expect(invalidate.mock.calls.map(([f]) => f?.queryKey)).toEqual([["community"]]);
});

test("a sessionsChanged message refreshes the sessions and the calendar", () => {
  const client = new QueryClient();
  const invalidate = vi.spyOn(client, "invalidateQueries");

  applyRealtime(client, "sessionsChanged");

  expect(invalidate.mock.calls.map(([f]) => f?.queryKey)).toEqual([["sessions"], ["streams"]]);
});

test("a notification message refreshes the bell", () => {
  const client = new QueryClient();
  const invalidate = vi.spyOn(client, "invalidateQueries");

  applyRealtime(client, "notification");

  expect(invalidate.mock.calls.map(([f]) => f?.queryKey)).toEqual([["notifications"]]);
});
