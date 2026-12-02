import { Link } from "react-router";
import { Alert } from "../ui/Alert";
import { Button } from "../ui/Button";

/** Shown on Overview, Streams, Clips and Analytics while Twitch is disconnected. */
export function TwitchDisconnectedBanner({ lastSync, onReconnect }: { lastSync: string; onReconnect?: () => void }) {
  return (
    <Alert
      tone="warning"
      title="Twitch is not connected"
      action={
        <Button size="sm" variant="twitch" onClick={onReconnect}>
          Reconnect Twitch
        </Button>
      }
    >
      You are looking at data from the last sync ({lastSync}). Schedule changes will not reach Twitch until you reconnect.
    </Alert>
  );
}

export function IntegrationStatusPill({ name, connected, href }: { name: string; connected: boolean; href?: string }) {
  const content = (
    <>
      <i />
      {name}
      <span>{connected ? "Connected" : "Not connected"}</span>
    </>
  );
  const className = `istat ${connected ? "connected" : "disconnected"}`;
  return href ? (
    <Link className={className} to={href} data-short={name.slice(0, 2)} aria-label={`${name}: ${connected ? "Connected" : "Not connected"}`} title={`${name}: ${connected ? "Connected" : "Not connected"}`}>
      {content}
    </Link>
  ) : (
    <span className={className}>{content}</span>
  );
}
