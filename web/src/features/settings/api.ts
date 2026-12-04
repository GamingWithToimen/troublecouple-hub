import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { apiGet, apiSend } from "../../lib/api/client";
import { SESSION_KEY } from "../auth/api";
import type { IntegrationState, Provider } from "./IntegrationCard";

export interface Profile {
  displayName: string;
  twitchLogin: string | null;
  avatarUrl: string | null;
  bio: string;
  language: string;
  timeZone: string;
  pronouns: string | null;
}
export type ProfileInput = Pick<Profile, "displayName" | "bio" | "language" | "timeZone"> & { pronouns: string };

export interface NotificationRow {
  event: string;
  inApp: boolean;
  email: boolean;
  discordDm: boolean;
}
export interface NotificationPreferences {
  events: NotificationRow[];
  quietHoursEnabled: boolean;
  quietHoursStart: string;
  quietHoursEnd: string;
  /** D33: who gets the Discord DMs. */
  dmRecipients?: DmRecipient[];
}

export interface DmRecipient {
  discordUserId: string;
  name: string;
}

export interface IntegrationInfo {
  provider: Provider;
  state: IntegrationState;
  accountName: string | null;
  connectedAt: string | null;
  permissionCount: number;
  lastErrorMessage: string | null;
  lastSyncAt?: string | null;
}

export interface TeamMember {
  id: string;
  displayName: string;
  avatarUrl: string | null;
  teamRole: "owner" | "co_owner" | "moderator";
  access: string;
}

const get = <T,>(path: string) => ({ queryKey: [path], queryFn: ({ signal }: { signal: AbortSignal }) => apiGet<T>(path, signal) });

export const useProfile = () => useQuery(get<Profile>("/api/me/profile"));
export const useNotificationPreferences = () => useQuery(get<NotificationPreferences>("/api/me/notification-preferences"));
export const useDmCandidates = (q: string) => useQuery({ ...get<DmRecipient[]>(`/api/me/dm-candidates?q=${encodeURIComponent(q)}`), enabled: q !== "" });
export const useIntegrations = () => useQuery({ ...get<IntegrationInfo[]>("/api/integrations"), staleTime: 60_000 });

/** The Twitch card state for banners, pills and badges; "unknown" while loading so nothing flashes. */
export function useTwitchState(): IntegrationState | "unknown" {
  const { data } = useIntegrations();
  return data?.find((i) => i.provider === "twitch")?.state ?? "unknown";
}

function useIntegrationMutation<T>(run: () => Promise<T>) {
  const client = useQueryClient();
  return useMutation({ mutationFn: run, onSettled: () => client.invalidateQueries({ queryKey: ["/api/integrations"] }) });
}

export const useSyncTwitch = () => useIntegrationMutation(() => apiSend<IntegrationInfo>("POST", "/api/integrations/twitch/sync"));
export const useDisconnectTwitch = () => useIntegrationMutation(() => apiSend("DELETE", "/api/integrations/twitch"));
export const useRestoreTwitch = () => useIntegrationMutation(() => apiSend<IntegrationInfo>("POST", "/api/integrations/twitch/restore"));

/** Reconnect is the same Twitch flow as sign-in: a full page navigation (OAuth + PKCE). */
export const connectTwitch = () => window.location.assign("/api/integrations/twitch/connect");
export const useTeam = () => useQuery(get<TeamMember[]>("/api/team"));

/** Delete workspace (Phase 11): on success the session is gone, so every cached query is dropped. */
export function useDeleteWorkspace() {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (confirmName: string) => apiSend("DELETE", "/api/workspace", { confirmName }),
    onSuccess: () => {
      client.setQueryData(SESSION_KEY, null);
      client.removeQueries({ predicate: (q) => q.queryKey[0] !== SESSION_KEY[0] });
    },
  });
}

function useSave<TBody, TResult>(method: "PUT", path: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (body: TBody) => apiSend<TResult>(method, path, body),
    onSuccess: (data) => client.setQueryData([path], data),
  });
}

export const useSaveProfile = () => useSave<ProfileInput, Profile>("PUT", "/api/me/profile");
export const useSaveNotifications = () =>
  useSave<Pick<NotificationPreferences, "events" | "quietHoursEnabled"> & { dmRecipientIds: string[] }, NotificationPreferences>("PUT", "/api/me/notification-preferences");
