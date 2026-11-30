import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { apiGet, apiSend } from "../../lib/api/client";

export type SessionTab = "upcoming" | "mine" | "past";
export type ShownStatus = "open" | "soon" | "full";
export type Platform = "pc" | "cross_play" | "playstation" | "xbox" | "switch" | "browser";
export type Audience = "everyone" | "discord_members" | "subscribers" | "vips_and_mods";

/** A session card or past row (api.md §10). */
export interface SessionCard {
  id: string;
  title: string;
  game: { id: string; name: string; boxArtUrl: string };
  startsAt: string;
  platform: Platform;
  maxPlayers: number;
  joined: number;
  waiting: number;
  status: "scheduled" | "cancelled" | "completed";
  shownStatus: ShownStatus;
  host: { id: string; name: string };
  voice: { id: string; name: string } | null;
  audience: Audience;
  notes: string | null;
  players: { name: string; avatarUrl: string | null }[];
  me: "joined" | "waitlisted" | null;
  myPosition: number | null;
  result: string | null;
  mvp: { name: string } | null;
}

export interface SessionDetail extends SessionCard {
  etag: string;
  playersAll: { participantId: string; name: string; avatarUrl: string | null; host: boolean; me: boolean; source: "hub" | "discord" }[];
  waitlist: { participantId: string; name: string; position: number }[];
  discordUrl: string | null;
}

export interface SessionInput {
  categoryId: string | null;
  title: string;
  date: string;
  time: string;
  platform: Platform;
  maxPlayers: number;
  voiceChannelId: string | null;
  audience: Audience;
  notes: string;
  addMe?: boolean;
}

/** Every sessions query lives under this key; the sessionsChanged message invalidates it. */
export const SESSIONS = ["sessions"];

export const useSessions = (tab: SessionTab) =>
  useQuery({ queryKey: [...SESSIONS, tab], queryFn: ({ signal }) => apiGet<SessionCard[]>(`/api/sessions?tab=${tab}`, signal) });

export const useSessionDetail = (id: string | null) =>
  useQuery({ queryKey: [...SESSIONS, "detail", id], queryFn: ({ signal }) => apiGet<SessionDetail>(`/api/sessions/${id}`, signal), enabled: id !== null });

const useInvalidate = () => {
  const client = useQueryClient();
  return () => {
    void client.invalidateQueries({ queryKey: SESSIONS });
    void client.invalidateQueries({ queryKey: ["streams"] });
  };
};

export const useJoinSession = () => {
  const invalidate = useInvalidate();
  return useMutation({
    mutationFn: ({ id, join }: { id: string; join: boolean }) =>
      apiSend<{ status: "joined" | "waitlisted" | "left"; position: number | null }>(join ? "POST" : "DELETE", `/api/sessions/${id}/join`),
    onSettled: invalidate,
  });
};

export const useSaveSession = () => {
  const invalidate = useInvalidate();
  return useMutation({
    mutationFn: ({ input, existing }: { input: SessionInput; existing?: SessionDetail }) =>
      existing
        ? apiSend<SessionDetail>("PUT", `/api/sessions/${existing.id}`, input, { "If-Match": `"${existing.etag}"` })
        : apiSend<SessionDetail>("POST", "/api/sessions", input),
    onSuccess: invalidate,
  });
};

export const useCancelSession = () => {
  const invalidate = useInvalidate();
  return useMutation({ mutationFn: (id: string) => apiSend<SessionDetail>("POST", `/api/sessions/${id}/cancel`), onSuccess: invalidate });
};

export const useSessionResult = () => {
  const invalidate = useInvalidate();
  return useMutation({
    mutationFn: ({ id, result, mvpParticipantId }: { id: string; result: string; mvpParticipantId: string | null }) =>
      apiSend<SessionDetail>("PUT", `/api/sessions/${id}/result`, { result, mvpParticipantId }),
    onSuccess: invalidate,
  });
};
