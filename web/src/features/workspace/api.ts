import { useQuery } from "@tanstack/react-query";
import { apiGet } from "../../lib/api/client";

export interface Workspace {
  name: string;
  timeZone: string;
  twitchChannelLogin: string;
}

/** GET /api/workspace: the single workspace (name, time zone, Twitch channel). */
export const useWorkspace = () =>
  useQuery({ queryKey: ["workspace"], queryFn: ({ signal }) => apiGet<Workspace>("/api/workspace", signal), staleTime: 5 * 60_000 });
