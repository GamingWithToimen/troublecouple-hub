import { useQuery } from "@tanstack/react-query";
import { apiGet } from "../../lib/api/client";
import { LIVE_KEY, type LiveStats } from "../../lib/realtime";

/** Live state for the console, sidebar and LIVE badge; SignalR keeps it current, a slow refetch is the safety net. */
export const useLive = () =>
  useQuery({ queryKey: LIVE_KEY, queryFn: ({ signal }) => apiGet<LiveStats>("/api/live", signal), refetchInterval: 60_000 });
