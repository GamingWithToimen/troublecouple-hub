import { HubConnectionBuilder, LogLevel } from "@microsoft/signalr";
import type { QueryClient } from "@tanstack/react-query";

/** The live console's numbers (GET /api/live and the liveStats message). */
export interface LiveStats {
  live: boolean;
  streamId: string | null;
  title: string | null;
  categoryName: string | null;
  startedAt: string | null;
  viewers: number;
  chatPerMinute: number;
  followsThisStream: number;
}

export const LIVE_KEY = ["live"];

/**
 * Maps a server message to the cache (architecture.md §7): most messages only invalidate, so REST stays the single
 * source of data; liveStats carries the numbers itself because they change every minute.
 */
export function applyRealtime(client: QueryClient, message: string, payload?: unknown) {
  switch (message) {
    case "liveStatusChanged":
      void client.invalidateQueries({ queryKey: LIVE_KEY });
      void client.invalidateQueries({ queryKey: ["streams"] });
      void client.invalidateQueries({ queryKey: ["analytics"] });
      break;
    case "liveStats":
      client.setQueryData(LIVE_KEY, payload as LiveStats);
      break;
    case "syncStatusChanged":
      void client.invalidateQueries({ queryKey: ["streams"] });
      break;
    case "clipsChanged":
      void client.invalidateQueries({ queryKey: ["clips"] });
      break;
    case "communityChanged":
      void client.invalidateQueries({ queryKey: ["community"] });
      break;
    case "sessionsChanged":
      void client.invalidateQueries({ queryKey: ["sessions"] });
      void client.invalidateQueries({ queryKey: ["streams"] });
      break;
    case "notification":
      void client.invalidateQueries({ queryKey: ["notifications"] });
      break;
  }
}

/** Opens /hubs/live with the session cookie and keeps it open; returns a function that closes it. */
/** `onMessage` sees every message after the cache is updated (for example to show a toast). */
export function connectRealtime(client: QueryClient, onMessage?: (message: string, payload?: unknown) => void): () => void {
  const connection = new HubConnectionBuilder()
    .withUrl("/hubs/live")
    .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
    .configureLogging(LogLevel.Warning)
    .build();

  for (const message of ["liveStatusChanged", "liveStats", "syncStatusChanged", "clipsChanged", "communityChanged", "sessionsChanged", "notification"]) {
    connection.on(message, (payload?: unknown) => {
      applyRealtime(client, message, payload);
      onMessage?.(message, payload);
    });
  }
  // Messages sent while disconnected are gone: refresh what they would have changed.
  connection.onreconnected(() => {
    applyRealtime(client, "liveStatusChanged");
    applyRealtime(client, "communityChanged");
    applyRealtime(client, "sessionsChanged");
    applyRealtime(client, "notification");
  });

  let stopped = false;
  let timer: ReturnType<typeof setTimeout> | undefined;
  const start = () => {
    connection.start().catch(() => {
      if (!stopped) timer = setTimeout(start, 10_000);
    });
  };
  // Start one tick later: React StrictMode mounts, unmounts and mounts again in development, and a connection
  // stopped during negotiation only produces a console error.
  timer = setTimeout(start, 0);
  return () => {
    stopped = true;
    clearTimeout(timer);
    void connection.stop();
  };
}
