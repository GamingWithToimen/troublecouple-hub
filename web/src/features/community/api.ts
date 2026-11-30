import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { apiGet, apiSend } from "../../lib/api/client";
import { useSession } from "../auth/api";
import { toMemberParams, type MemberFilters } from "./filters";

/** The derived display role (database.md §3.5); "discord" is a Discord-only member, "viewer" is on Twitch without following. */
export type MemberRole = "mod" | "vip" | "sub" | "follower" | "banned" | "discord" | "viewer";

export interface MemberRow {
  id: string;
  name: string;
  role: MemberRole;
  since: string | null;
  watchHours: number;
  chatMessages: number;
  lastSeenAt: string;
  online: boolean;
  discord: boolean;
}

export interface MemberCounts {
  all: number;
  mod: number;
  vip: number;
  sub: number;
  follower: number;
  banned: number;
}

export interface MemberPage {
  items: MemberRow[];
  page: number;
  totalPages: number;
  total: number;
  counts: MemberCounts;
}

export interface MemberDetail extends MemberRow {
  subMonths: number;
  twitchLogin: string | null;
  discordUsername: string | null;
  linked: boolean;
  activity: { type: string; text: string; at: string }[];
  notes: { id: string; author: string; body: string; at: string }[];
}

export interface QueueItem {
  id: string;
  author: string;
  text: string;
  reason: string;
  heldAt: string;
  memberId: string | null;
}

export interface CommunitySummary {
  followers: { total: number; thisMonth: number };
  activeChatters: { total: number; newThisMonth: number };
  subscribers: { total: number; thisMonth: number };
  discord: { connected: boolean; members: number; thisWeek: number };
}

export interface ModerationSummary {
  timeouts: number;
  bans: number;
  automodHolds: number;
}

export interface Activity {
  id: string;
  type: "follow" | "subscribe" | "resubscribe" | "gift_subs" | "raid" | "discord_join";
  actor: string;
  text: string;
  at: string;
}

export type CommunityEventType = "discord_event" | "stream_event" | "gaming_session";

export interface CommunityEvent {
  id: string;
  name: string;
  type: CommunityEventType;
  startsAt: string;
  discordEventId: string | null;
}

export interface MemberActionResult {
  member: MemberDetail;
  /** A Discord half was queued (the toast says "Applied on Twitch and Discord."). */
  discord: boolean;
}

/** Every community query lives under this key; the communityChanged message invalidates it. */
export const COMMUNITY = ["community"];

const get = <T,>(path: string) => ({ queryKey: [...COMMUNITY, path], queryFn: ({ signal }: { signal: AbortSignal }) => apiGet<T>(path, signal) });

export const membersPath = (f: MemberFilters, base = "/api/members") => {
  const q = toMemberParams(f).toString();
  return q ? `${base}?${q}` : base;
};

export const useMembers = (f: MemberFilters) => useQuery({ ...get<MemberPage>(membersPath(f)), placeholderData: keepPreviousData });

export const useMember = (id: string | null) => useQuery({ ...get<MemberDetail>(`/api/members/${id}`), enabled: id !== null });

/** Twitch drops a hold after about 5 minutes; the list refreshes while anything is waiting so expired holds leave it. */
export const HOLD_MINUTES = 5;
const whilePending = (n: number | undefined) => (n ? 30_000 : false);

export const useQueue = () => useQuery({ ...get<QueueItem[]>("/api/moderation/queue"), refetchInterval: (q) => whilePending(q.state.data?.length) });

/** The nav badge count; only asked for by people who may read the community (moderators need that area). */
export const useQueueCount = () => {
  const s = useSession().data;
  const allowed = !!s && (s.user.teamRole !== "moderator" || s.permissions.includes("community.read"));
  return useQuery({ ...get<{ count: number }>("/api/moderation/queue/count"), enabled: allowed, refetchInterval: (q) => whilePending(q.state.data?.count) });
};

export const useCommunitySummary = () => useQuery(get<CommunitySummary>("/api/community/summary"));

export const useModerationSummary = () => useQuery(get<ModerationSummary>("/api/moderation/summary?days=7"));

export const useActivity = () => useQuery(get<Activity[]>("/api/activity?limit=10"));

export const useEvents = () => useQuery(get<CommunityEvent[]>("/api/events"));

const useInvalidate = () => {
  const client = useQueryClient();
  return () => client.invalidateQueries({ queryKey: COMMUNITY });
};

/** Allow or deny goes straight to Twitch; the item leaves the list at once and comes back if Twitch refuses. */
export const useResolveQueue = () => {
  const client = useQueryClient();
  const invalidate = useInvalidate();
  const key = [...COMMUNITY, "/api/moderation/queue"];
  return useMutation({
    mutationFn: ({ id, action }: { item: QueueItem; id: string; action: "allow" | "deny" }) =>
      apiSend<{ status: string }>("POST", `/api/moderation/queue/${id}/${action}`),
    onMutate: async ({ id }) => {
      await client.cancelQueries({ queryKey: key });
      const before = client.getQueryData<QueueItem[]>(key);
      client.setQueryData<QueueItem[]>(key, (items) => items?.filter((i) => i.id !== id));
      return { before };
    },
    onError: (_e, _v, context) => context?.before && client.setQueryData(key, context.before),
    onSettled: invalidate,
  });
};

export const useAddNote = (memberId: string) => {
  const invalidate = useInvalidate();
  return useMutation({ mutationFn: (body: string) => apiSend("POST", `/api/members/${memberId}/notes`, { body }), onSuccess: invalidate });
};

export type MemberAction = { kind: "vip"; on: boolean } | { kind: "timeout"; durationSec?: number } | { kind: "ban"; reason: string } | { kind: "unban" };

export const useMemberAction = (memberId: string) => {
  const invalidate = useInvalidate();
  return useMutation({
    mutationFn: (a: MemberAction) => {
      const base = `/api/members/${memberId}`;
      switch (a.kind) {
        case "vip":
          return apiSend<MemberActionResult>(a.on ? "POST" : "DELETE", `${base}/vip`);
        case "timeout":
          return apiSend<MemberActionResult>("POST", `${base}/timeout`, { durationSec: a.durationSec });
        case "ban":
          return apiSend<MemberActionResult>("POST", `${base}/ban`, { reason: a.reason });
        case "unban":
          return apiSend<MemberActionResult>("DELETE", `${base}/ban`);
      }
    },
    onSettled: invalidate,
  });
};

export const useDiscordPick = (q: string, enabled: boolean) =>
  useQuery({ ...get<{ id: string; name: string; joinedAt: string | null }[]>(`/api/members/discord${q ? `?q=${encodeURIComponent(q)}` : ""}`), enabled });

export const useLinkDiscord = (memberId: string) => {
  const invalidate = useInvalidate();
  return useMutation({
    mutationFn: (discordMemberId: string | null) =>
      discordMemberId
        ? apiSend<MemberActionResult>("POST", `/api/members/${memberId}/link`, { discordMemberId })
        : apiSend<MemberActionResult>("DELETE", `/api/members/${memberId}/link`),
    onSettled: invalidate,
  });
};

export const useCreateEvent = () => {
  const invalidate = useInvalidate();
  return useMutation({
    mutationFn: (e: { name: string; type: CommunityEventType; date: string; time: string }) => apiSend<CommunityEvent>("POST", "/api/events", e),
    onSuccess: invalidate,
  });
};
