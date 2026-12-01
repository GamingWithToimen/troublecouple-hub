import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { apiGet, apiSend } from "../../lib/api/client";
import { useSession } from "../auth/api";

export interface DiscordServer {
  name: string;
  iconUrl: string | null;
  guildId: string;
  boostTier: number;
  boostCount: number;
  createdAt: string;
  members: number;
  online: number;
  joinedThisWeek: number;
  leftThisWeek: number;
}

export interface DiscordActivity {
  days: { date: string; messages: number }[];
  online: number;
  messagesToday: number;
}

export interface DiscordChannelGroup {
  category: string;
  voice: boolean;
  channels: { id: string; name: string; type: string; messagesToday: number; share: number; inVoice: number }[];
}

export interface DiscordRecentMessage {
  author: string;
  bot: boolean;
  channel: string;
  text: string;
  at: string;
}

export interface DiscordRole {
  id: string;
  name: string;
  color: string;
  members: number;
  managed: boolean;
  syncedWithTwitch: boolean;
  hoist?: boolean;
  mentionable?: boolean;
}

export interface DiscordRoleInput {
  name: string;
  color: string;
  hoist: boolean;
  mentionable: boolean;
}

export interface DiscordModules {
  goLiveAlerts: boolean;
  clipFeed: boolean;
  welcomeMessages: boolean;
  subscriberRoleSync: boolean;
  birthdayShoutouts: boolean;
}

export interface DiscordBot {
  state: "online" | "connecting" | "offline";
  username: string | null;
  version: string;
  upSince: string | null;
  latencyMs: number | null;
  modules: DiscordModules;
}

export interface DiscordOption {
  id: string;
  name: string;
}

export interface DiscordNotifications {
  onGoLive: boolean;
  onScheduleChange: boolean;
  onClipViews: boolean;
  onRaid: boolean;
  goLiveChannelId: string | null;
  /** "role:<id>", "everyone" or "none". */
  mention: string;
  template: string;
  welcomeTemplate: string;
  logChannelId: string | null;
  scheduleChannelId: string | null;
  clipChannelId: string | null;
  welcomeChannelId: string | null;
  /** Where gaming sessions are posted (read-only here; defaults to #looking-for-group). */
  sessionChannelId?: string | null;
  channels: DiscordOption[];
  roles: DiscordOption[];
}

export type DiscordNotificationsInput = Omit<DiscordNotifications, "channels" | "roles">;

export interface DiscordModeration {
  automodFilter: boolean;
  blockUnknownLinks: boolean;
  capsFilter: boolean;
  raidProtection: boolean;
  slowModeGeneral: boolean;
  verificationLevel: "low" | "medium" | "high";
}

export interface DiscordLog {
  action: string;
  details: string | null;
  at: string;
}

export const DISCORD = ["discord"];

/** True while Discord is connected (the session knows; "error" still shows the page with its last data). */
export function useDiscordConnected() {
  const state = useSession().data?.integrations.discord;
  return state === "connected" || state === "error";
}

const useRead = <T,>(path: string, enabled: boolean, refetchInterval?: number) =>
  useQuery({ queryKey: [...DISCORD, path], queryFn: ({ signal }) => apiGet<T>(path, signal), enabled, refetchInterval });

export const useDiscordServer = (enabled: boolean) => useRead<DiscordServer>("/api/discord/server", enabled, 300_000);
export const useDiscordActivity = (enabled: boolean) => useRead<DiscordActivity>("/api/discord/activity?days=14", enabled, 60_000);
export const useDiscordChannels = (enabled: boolean) => useRead<DiscordChannelGroup[]>("/api/discord/channels", enabled, 60_000);
export const useDiscordRecent = (enabled: boolean) => useRead<DiscordRecentMessage[]>("/api/discord/messages/recent", enabled, 15_000);
export const useDiscordRoles = (enabled: boolean) => useRead<DiscordRole[]>("/api/discord/roles", enabled);
export const useDiscordBot = (enabled: boolean) => useRead<DiscordBot>("/api/discord/bot", enabled, 30_000);
export const useDiscordNotifications = (enabled: boolean) => useRead<DiscordNotifications>("/api/discord/notifications", enabled);
export const useDiscordModeration = (enabled: boolean) => useRead<DiscordModeration>("/api/discord/moderation", enabled);
export const useDiscordLogs = (enabled: boolean) => useRead<DiscordLog[]>("/api/discord/bot/logs?limit=20", enabled);

function useWrite<TBody, TResult>(run: (body: TBody) => Promise<TResult>, path: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: run,
    onSuccess: (data) => client.setQueryData([...DISCORD, path], data),
  });
}

export const useSaveNotifications = () =>
  useWrite((body: DiscordNotificationsInput) => apiSend<DiscordNotifications>("PUT", "/api/discord/notifications", body), "/api/discord/notifications");

export const useSaveModeration = () =>
  useWrite((body: DiscordModeration) => apiSend<DiscordModeration>("PUT", "/api/discord/moderation", body), "/api/discord/moderation");

export const useSetModules = () =>
  useWrite((body: Partial<DiscordModules>) => apiSend<DiscordBot>("PATCH", "/api/discord/bot/modules", body), "/api/discord/bot");

export const useSendTest = () => useMutation({ mutationFn: (template: string) => apiSend<{ channel: string }>("POST", "/api/discord/notifications/test", { template }) });

export const useRestartBot = () => {
  const client = useQueryClient();
  return useMutation({
    mutationFn: () => apiSend("POST", "/api/discord/bot/restart"),
    onSettled: () => client.invalidateQueries({ queryKey: DISCORD }),
  });
};

/** Settings → Integrations: refresh the server now, or disconnect (optionally removing TC Bot from the server). */
export const useSyncDiscord = () => {
  const client = useQueryClient();
  return useMutation({
    mutationFn: () => apiSend<{ state: string; lastErrorMessage: string | null }>("POST", "/api/integrations/discord/sync"),
    onSettled: () => {
      void client.invalidateQueries({ queryKey: ["/api/integrations"] });
      void client.invalidateQueries({ queryKey: DISCORD });
    },
  });
};

export const useDisconnectDiscord = () => {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (leaveServer: boolean) => apiSend("DELETE", `/api/integrations/discord?leaveServer=${leaveServer}`),
    onSettled: () => {
      void client.invalidateQueries({ queryKey: ["/api/integrations"] });
      void client.invalidateQueries({ queryKey: ["session"] });
    },
  });
};

const ROLES = [...DISCORD, "/api/discord/roles"];

/** Roles from the hub (owner request 30 Nov 2026): Discord is called directly, so the answer is Discord's own. */
export const useSaveRole = () => {
  const client = useQueryClient();
  return useMutation({
    mutationFn: ({ id, input }: { id: string | null; input: DiscordRoleInput }) =>
      id ? apiSend<DiscordRole>("PUT", `/api/discord/roles/${id}`, input) : apiSend<DiscordRole>("POST", "/api/discord/roles", input),
    onSuccess: () => client.invalidateQueries({ queryKey: ROLES }),
  });
};

export const useDeleteRole = () => {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => apiSend("DELETE", `/api/discord/roles/${id}`),
    onSuccess: () => client.invalidateQueries({ queryKey: ROLES }),
  });
};
