import { TwitchDisconnectedBanner } from "../../components/layout/IntegrationBanner";
import { connectTwitch, useIntegrations } from "../settings/api";
import { fd, ft, isoD } from "./format";

/** The prototype's twitchBanner(): shown on Twitch pages while Twitch is not connected (or needs attention). */
export function TwitchBanner() {
  const { data } = useIntegrations();
  const twitch = data?.find((i) => i.provider === "twitch");
  if (!twitch || twitch.state === "connected") return null;
  const last = twitch.lastSyncAt ? new Date(twitch.lastSyncAt) : null;
  const lastSync = last ? `${isoD(last) === isoD(new Date()) ? "today" : fd(last)}, ${ft(last)}` : "never";
  return <TwitchDisconnectedBanner lastSync={lastSync} onReconnect={connectTwitch} />;
}
