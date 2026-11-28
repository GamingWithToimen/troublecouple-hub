import { Alert } from "../../components/ui/Alert";
import { Badge } from "../../components/ui/Badge";
import { Button } from "../../components/ui/Button";
import { Icon, type IconName } from "../../components/ui/Icon";

export type Provider = "twitch" | "discord" | "youtube" | "streamelements" | "kick";
export type IntegrationState = "connected" | "disconnected" | "error" | "unavailable";

export const PROVIDERS: Record<Provider, { name: string; color: string; icon: IconName; account?: string; description: string }> = {
  twitch: { name: "Twitch", color: "#9146ff", icon: "radio", account: "troublecouple", description: "Stream status, schedule, clips, followers and chat moderation." },
  discord: { name: "Discord", color: "#5865f2", icon: "discord", account: "TroubleCouple Clubhouse", description: "Server stats, roles, TC Bot alerts and moderation." },
  youtube: { name: "YouTube", color: "#ff0033", icon: "play", description: "Upload highlights to your YouTube channel automatically." },
  streamelements: { name: "StreamElements", color: "#1e2a5a", icon: "zap", description: "Alerts, tips and loyalty points shown alongside Twitch data." },
  kick: { name: "Kick", color: "#2b2b36", icon: "radio", description: "Multistream support is not available yet. Planned for 2027." },
};

interface IntegrationCardProps {
  provider: Provider;
  state: IntegrationState;
  /** The connected account; the design-system page falls back to the prototype's example. */
  accountName?: string | null;
  permissionCount?: number;
  errorMessage?: string | null;
  lastSyncAt?: string | null;
  /** Handlers exist for providers whose phase has landed; other real cards show disabled buttons. */
  onConnect?: () => void;
  onSync?: () => void;
  onDisconnect?: () => void;
  busy?: boolean;
}

/** "4 min ago", like the prototype card. */
export function syncedAgo(iso: string, now: Date = new Date()): string {
  const m = Math.round((now.getTime() - new Date(iso).getTime()) / 6e4);
  if (m < 1) return "just now";
  if (m < 60) return `${m} min ago`;
  if (m < 1440) return `${Math.round(m / 60)} h ago`;
  return `${Math.round(m / 1440)} d ago`;
}

export function IntegrationCard({ provider, state, accountName, permissionCount, errorMessage, lastSyncAt, onConnect, onSync, onDisconnect, busy }: IntegrationCardProps) {
  const p = PROVIDERS[provider];
  // Without real data (the design-system page) the card shows the prototype's example content.
  const example = accountName === undefined;
  const connectVariant = provider === "twitch" ? "twitch" : provider === "discord" ? "discord" : "primary";
  // Real cards without a handler (Discord until Phase 7) cannot act yet; the example cards keep the prototype look.
  const inactive = (handler?: () => void) => !example && !handler;
  return (
    <div className={`integ ${state}`}>
      <span className="ilogo" style={{ background: p.color }}>
        <Icon name={p.icon} size="lg" />
      </span>
      <div className="tx">
        <h4>
          {p.name}
          <Badge status={state} />
        </h4>
        <p>{p.description}</p>
        {state === "connected" && (
          <div className="meta">
            <span>
              <Icon name="user" size="sm" />
              {accountName ?? p.account}
            </span>
            {(example || lastSyncAt) && (
              <span>
                <Icon name="refresh" size="sm" />
                Synced {lastSyncAt ? syncedAgo(lastSyncAt) : "4 min ago"}
              </span>
            )}
            {provider === "twitch" ? (
              <span>
                <Icon name="lock" size="sm" />
                {permissionCount ?? 6} permissions
              </span>
            ) : (
              <span>
                <Icon name="bot" size="sm" />
                TC Bot online
              </span>
            )}
          </div>
        )}
        {state === "error" && (
          <div style={{ marginTop: 10 }}>
            <Alert tone="warning" title={errorMessage ?? "Token expired on 27 Nov"}>
              {example ? `Alerts from ${p.name} are paused until you reconnect.` : `${p.name} features are paused until you reconnect.`}
            </Alert>
          </div>
        )}
      </div>
      <div className="acts">
        {state === "connected" && (
          <>
            <Button size="sm" icon="refresh" onClick={onSync} disabled={inactive(onSync) || busy}>
              Sync now
            </Button>
            <Button size="sm" variant="ghost" onClick={onDisconnect} disabled={inactive(onDisconnect) || busy}>
              Disconnect
            </Button>
          </>
        )}
        {state === "error" && (
          <Button size="sm" variant="primary" onClick={onConnect} disabled={inactive(onConnect)}>
            Reconnect
          </Button>
        )}
        {state === "unavailable" && (
          <Button size="sm" icon="lock" disabled>Coming soon</Button>
        )}
        {state === "disconnected" && (
          <Button size="sm" variant={connectVariant} onClick={onConnect} disabled={inactive(onConnect)}>
            Connect {p.name}
          </Button>
        )}
      </div>
    </div>
  );
}
