import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { apiGet, apiSend } from "../../lib/api/client";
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
}

export interface IntegrationInfo {
  provider: Provider;
  state: IntegrationState;
  accountName: string | null;
  connectedAt: string | null;
  permissionCount: number;
  lastErrorMessage: string | null;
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
export const useIntegrations = () => useQuery(get<IntegrationInfo[]>("/api/integrations"));
export const useTeam = () => useQuery(get<TeamMember[]>("/api/team"));

function useSave<TBody, TResult>(method: "PUT", path: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (body: TBody) => apiSend<TResult>(method, path, body),
    onSuccess: (data) => client.setQueryData([path], data),
  });
}

export const useSaveProfile = () => useSave<ProfileInput, Profile>("PUT", "/api/me/profile");
export const useSaveNotifications = () =>
  useSave<Pick<NotificationPreferences, "events" | "quietHoursEnabled">, NotificationPreferences>("PUT", "/api/me/notification-preferences");
