import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { apiGet, apiSend } from "../../lib/api/client";

/** A gaming session on the stream calendar (api.md §6). */
export interface CalendarSession {
  id: string;
  title: string;
  game: string;
  startsAt: string;
}

export interface Category {
  id: string;
  twitchId: string;
  name: string;
  boxArtUrl: string;
}

export type StreamStatus = "draft" | "scheduled" | "live" | "ended" | "cancelled";
export type SyncStatus = "not_synced" | "pending" | "synced" | "failed";

export interface Stream {
  id: string;
  title: string;
  /** Null for broadcasts imported from Twitch: past broadcasts do not say which game was played (D27). */
  category: Category | null;
  startsAt: string;
  /** yyyy-mm-dd and HH:mm in Amsterdam time, as the form edits them. */
  date: string;
  time: string;
  durationMin: number;
  status: StreamStatus;
  description: string;
  tags: string[];
  postDiscordAlert: boolean;
  cancelReason: string | null;
  syncStatus: SyncStatus;
  syncError: string | null;
  stats: { avgViewers: number; peakViewers: number; followersGained: number; chatMessages: number } | null;
  etag: string;
  /** Set once the stream was broadcast on Twitch (live now, ended, or imported). */
  twitchStreamId?: string | null;
}

export interface StreamInput {
  title: string;
  categoryId: string | null;
  date: string;
  time: string;
  durationMin: number;
  status: "scheduled" | "draft";
  description: string;
  tags: string[];
  postDiscordAlert: boolean;
}

const STREAMS = ["streams"];

/** While a change is on its way to Twitch, keep asking so "Waiting to sync" turns into the result by itself. */
const whileSyncing = (streams: Stream[] | undefined) => (streams?.some((s) => s.syncStatus === "pending") ? 3000 : false);

export const useCalendar = (from: string, to: string) =>
  useQuery({
    queryKey: [...STREAMS, "range", from, to],
    queryFn: ({ signal }) => apiGet<{ streams: Stream[]; sessions: CalendarSession[] }>(`/api/streams?from=${from}&to=${to}`, signal),
    refetchInterval: (q) => whileSyncing(q.state.data?.streams),
  });

export const useUpcoming = () =>
  useQuery({
    queryKey: [...STREAMS, "upcoming"],
    queryFn: ({ signal }) => apiGet<Stream[]>("/api/streams/upcoming", signal),
    refetchInterval: (q) => whileSyncing(q.state.data),
  });

export const usePast = (enabled: boolean) =>
  useQuery({
    queryKey: [...STREAMS, "past"],
    queryFn: ({ signal }) => apiGet<{ items: Stream[]; page: number; totalPages: number }>("/api/streams/past?page=1", signal),
    enabled,
  });

/** One stream by id, for links to a stream whose month is not shown yet (search, notifications). */
export const useStream = (id: string | null) =>
  useQuery({ queryKey: [...STREAMS, "one", id], queryFn: ({ signal }) => apiGet<Stream>(`/api/streams/${id}`, signal), enabled: id !== null });

export const useCategories = (q: string) =>
  useQuery({
    queryKey: ["categories", q],
    queryFn: ({ signal }) => apiGet<Category[]>(`/api/categories?q=${encodeURIComponent(q)}`, signal),
    staleTime: 5 * 60_000,
  });

/** Every stream change refreshes the calendar, tables, Overview and sidebar. */
function useStreamMutation<TArgs, TResult>(run: (args: TArgs) => Promise<TResult>) {
  const client = useQueryClient();
  return useMutation({ mutationFn: run, onSettled: () => client.invalidateQueries({ queryKey: STREAMS }) });
}

export const useSaveStream = () =>
  useStreamMutation(({ input, existing }: { input: StreamInput; existing?: Stream }) =>
    existing ? apiSend<Stream>("PUT", `/api/streams/${existing.id}`, input, { "If-Match": `"${existing.etag}"` }) : apiSend<Stream>("POST", "/api/streams", input),
  );

export const usePublish = () => useStreamMutation((id: string) => apiSend<Stream>("POST", `/api/streams/${id}/publish`));
export const useCancelStream = () => useStreamMutation(({ id, reason }: { id: string; reason?: string }) => apiSend<Stream>("POST", `/api/streams/${id}/cancel`, { reason }));
export const useDeleteStream = () => useStreamMutation((id: string) => apiSend("DELETE", `/api/streams/${id}`));
export const useRestoreStream = () => useStreamMutation((id: string) => apiSend<Stream>("POST", `/api/streams/${id}/restore`));
export const useRetrySync = () => useStreamMutation((id: string) => apiSend<Stream>("POST", `/api/streams/${id}/sync`));

/** The game, or a neutral label for an imported broadcast without one. */
export const categoryName = (s: Pick<Stream, "category">) => s.category?.name ?? "Twitch broadcast";

export const useImportFromTwitch = () =>
  useStreamMutation(() => apiSend<{ added: number; completed: number; alreadyKnown: number }>("POST", "/api/streams/import"));

export interface CsvImportResult {
  added: number;
  updated: number;
  kept: number;
  /** yyyy-mm-dd days with different streams: Twitch's day totals cannot be split between them. */
  skippedDays: string[];
  /** Restarted streams (same title, same day) joined into one (D28). */
  merged?: number;
}

/** D27/D28: the Creator Dashboard "Analytics and Revenue by day" export; analytics change with it. */
export const useImportCsv = () => {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (file: File) => {
      const form = new FormData();
      form.append("file", file);
      return apiSend<CsvImportResult>("POST", "/api/streams/import-csv", form);
    },
    onSettled: () => Promise.all([client.invalidateQueries({ queryKey: STREAMS }), client.invalidateQueries({ queryKey: ["analytics"] })]),
  });
};
