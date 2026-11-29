import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { apiGet, apiSend } from "../../lib/api/client";
import { toParams, type ClipFilters } from "./filters";

export type ClipStatus = "published" | "processing" | "draft" | "archived";

export interface Clip {
  id: string;
  /** "upload": an mp4 the team uploaded to the hub (D31); its url is the hub's own media link. */
  kind: "clip" | "highlight" | "upload";
  title: string;
  game: string | null;
  creatorName: string;
  createdAt: string;
  durationSec: number;
  views: number;
  /** Decision D5: views in the first 24 hours ("Fastest start"); Twitch clips have no likes. */
  viewsFirst24h: number;
  status: ClipStatus;
  thumbnailUrl: string;
  url: string;
  streamId: string | null;
}

export interface ClipFacets {
  all: number;
  clips: number;
  highlights: number;
  games: string[];
  totalViews: number;
  uploads?: number;
}

export interface ClipPage {
  items: Clip[];
  page: number;
  totalPages: number;
  total: number;
  matching: number;
  facets: ClipFacets;
}

export const CLIPS = ["clips"];

const listPath = (f: ClipFilters) => {
  const q = toParams(f, { withView: false }).toString();
  return q ? `/api/clips?${q}` : "/api/clips";
};

export const useClips = (f: ClipFilters) =>
  useQuery({ queryKey: [...CLIPS, "list", listPath(f)], queryFn: ({ signal }) => apiGet<ClipPage>(listPath(f), signal), placeholderData: keepPreviousData });

export const useClip = (id: string | null) =>
  useQuery({ queryKey: [...CLIPS, "one", id], queryFn: ({ signal }) => apiGet<Clip>(`/api/clips/${id}`, signal), enabled: id !== null });

export const useToReview = () => useQuery({ queryKey: [...CLIPS, "to-review"], queryFn: ({ signal }) => apiGet<{ count: number }>("/api/clips/to-review", signal) });

/** Optimistic: the modal shows the new status at once (design-analysis: instant clip status change). */
export const useSetClipStatus = () => {
  const client = useQueryClient();
  return useMutation({
    mutationFn: ({ id, status }: { id: string; status: ClipStatus }) => apiSend<Clip>("PATCH", `/api/clips/${id}`, { status }),
    onMutate: ({ id, status }) => {
      const key = [...CLIPS, "one", id];
      const before = client.getQueryData<Clip>(key);
      if (before) client.setQueryData(key, { ...before, status });
      return { key, before };
    },
    onError: (_e, _v, ctx) => {
      if (ctx?.before) client.setQueryData(ctx.key, ctx.before);
    },
    onSettled: () => client.invalidateQueries({ queryKey: CLIPS }),
  });
};

/** D31: removes an uploaded clip and its file (Twitch clips are archived instead). */
export const useDeleteClip = () => {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => apiSend("DELETE", `/api/clips/${id}`),
    onSuccess: (_r, id) => client.removeQueries({ queryKey: [...CLIPS, "one", id] }),
    onSettled: () => client.invalidateQueries({ queryKey: CLIPS }),
  });
};

/** Every existing clip of the channel (the sync itself only looks back 48 hours). */
export const useImportClips = () => {
  const client = useQueryClient();
  return useMutation({
    mutationFn: () => apiSend<{ added: number; updated: number }>("POST", "/api/clips/import"),
    onSettled: () => client.invalidateQueries({ queryKey: CLIPS }),
  });
};

export const useSyncClips = () => {
  const client = useQueryClient();
  return useMutation({
    mutationFn: () => apiSend<{ added: number; updated: number }>("POST", "/api/clips/sync"),
    onSettled: () => client.invalidateQueries({ queryKey: CLIPS }),
  });
};
