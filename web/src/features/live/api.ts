import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { apiGet, apiSend } from "../../lib/api/client";
import { LIVE_KEY, type LiveStats } from "../../lib/realtime";

/** Live state for the console, sidebar and LIVE badge; SignalR keeps it current, a slow refetch is the safety net. */
export const useLive = () =>
  useQuery({ queryKey: LIVE_KEY, queryFn: ({ signal }) => apiGet<LiveStats>("/api/live", signal), refetchInterval: 60_000 });

/** Decision D29: Twitch clips the last 30 seconds; the clip reaches Content & Clips with the next sync. */
export const useClipIt = () => {
  const client = useQueryClient();
  return useMutation({
    mutationFn: () => apiSend<{ id: string; editUrl: string }>("POST", "/api/live/clip"),
    onSuccess: () => {
      // The 5-minute sync picks it up; refreshing after Twitch's processing time usually shows it sooner.
      setTimeout(() => void client.invalidateQueries({ queryKey: ["clips"] }), 15_000);
    },
  });
};
