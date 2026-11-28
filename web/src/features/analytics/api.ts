import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { apiGet } from "../../lib/api/client";

export type Range = "7d" | "30d" | "90d" | "12m";
export const RANGES: [Range, string][] = [
  ["7d", "7 days"],
  ["30d", "30 days"],
  ["90d", "90 days"],
  ["12m", "12 months"],
];

export interface Period {
  avgViewers: number;
  peakViewers: number;
  followersGained: number;
  hoursStreamed: number;
  streams: number;
}
export interface Summary {
  current: Period;
  previous: Period;
  sparklines: { avgViewers: number[]; peakViewers: number[]; followersGained: number[]; minutesStreamed: number[] };
}
export interface StreamPoint {
  label: string;
  tooltip: string;
  avg: number;
  peak: number;
  followers: number;
  streamId: string | null;
}
export interface Retention {
  streamTitle: string | null;
  minutes: number[];
  last: number[];
  average: number[];
}
export interface CategoryRow {
  game: string;
  hours: number;
  avgViewers: number;
}
export interface GrowthPoint {
  month: string;
  followers: number;
  discordMembers: number | null;
}
export interface BestStream {
  streamId: string;
  title: string;
  category: string;
  startsAt: string;
  avg: number;
  peak: number;
  durationMin: number;
  followers: number;
}
export interface HeatCell {
  day: string;
  hour: number;
  value: number | null;
  avgViewers: number | null;
}

/** One query per card, keyed under "analytics" so live and stream changes refresh them all. */
const useAnalytics = <T,>(name: string, path: string, range?: Range) =>
  useQuery({
    queryKey: ["analytics", name, range ?? ""],
    queryFn: ({ signal }) => apiGet<T>(path, signal),
    placeholderData: keepPreviousData,
    staleTime: 60_000,
  });

export const useSummary = (r: Range) => useAnalytics<Summary>("summary", `/api/analytics/summary?range=${r}`, r);
export const useStreamPoints = (r: Range) => useAnalytics<StreamPoint[]>("streams", `/api/analytics/streams?range=${r}`, r);
export const useLastStreams = (count: number) => useAnalytics<StreamPoint[]>(`last-${count}`, `/api/analytics/streams?last=${count}`);
export const useRetention = () => useAnalytics<Retention>("retention", "/api/analytics/retention");
export const useCategories = (r: Range) => useAnalytics<CategoryRow[]>("categories", `/api/analytics/categories?range=${r}`, r);
export const useGrowth = () => useAnalytics<GrowthPoint[]>("growth", "/api/analytics/growth?months=12");
export const useBestStreams = (r: Range) => useAnalytics<BestStream[]>("best", `/api/analytics/best-streams?range=${r}&limit=5`, r);
export const useHeatmap = (r: Range) => useAnalytics<HeatCell[]>("heatmap", `/api/analytics/audience-heatmap?range=${r}`, r);
