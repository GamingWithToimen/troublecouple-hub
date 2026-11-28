import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError, apiGet, apiSend } from "../../lib/api/client";

export interface Session {
  user: { id: string; displayName: string; twitchLogin: string | null; avatarUrl: string | null; teamRole: "owner" | "co_owner" | "moderator" };
  permissions: string[];
  integrations: { twitch: string; discord: string };
}

export const SESSION_KEY = ["session"];

/** The signed-in session, or null when signed out (401 is an answer, not an error). */
export const useSession = () =>
  useQuery({
    queryKey: SESSION_KEY,
    queryFn: async ({ signal }) => {
      try {
        return await apiGet<Session>("/api/auth/session", signal);
      } catch (error) {
        if (error instanceof ApiError && error.status === 401) return null;
        throw error;
      }
    },
    staleTime: 60_000,
    retry: false,
  });

export function useLogout() {
  const client = useQueryClient();
  return useMutation({
    mutationFn: () => apiSend("POST", "/api/auth/logout"),
    onSettled: () => {
      client.setQueryData(SESSION_KEY, null);
      client.removeQueries({ predicate: (q) => q.queryKey[0] !== SESSION_KEY[0] });
    },
  });
}

export const TEAM_ROLE_LABEL: Record<Session["user"]["teamRole"], string> = { owner: "Owner", co_owner: "Co-owner", moderator: "Moderator" };
