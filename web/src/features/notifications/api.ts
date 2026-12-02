import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { IconName } from "../../components/ui/Icon";
import { apiGet, apiSend } from "../../lib/api/client";

export interface HubNotification {
  id: string;
  type: string;
  icon: IconName;
  /** Plain text spans; never HTML. */
  title: { text: string; bold: boolean }[];
  link: string;
  createdAt: string;
  unread: boolean;
}

export interface NotificationPage {
  items: HubNotification[];
  page: number;
  totalPages: number;
  unread: number;
}

const NOTIFICATIONS = ["notifications"];

/** The bell; SignalR refreshes it, a slow refetch is the safety net. */
export const useNotifications = () =>
  useQuery({ queryKey: NOTIFICATIONS, queryFn: ({ signal }) => apiGet<NotificationPage>("/api/notifications", signal), refetchInterval: 5 * 60_000 });

export const useReadAll = () => {
  const client = useQueryClient();
  return useMutation({ mutationFn: () => apiSend("POST", "/api/notifications/read-all"), onSuccess: () => client.invalidateQueries({ queryKey: NOTIFICATIONS }) });
};
