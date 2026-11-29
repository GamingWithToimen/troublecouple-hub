import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { Button } from "../../components/ui/Button";
import { Icon } from "../../components/ui/Icon";
import { Modal } from "../../components/ui/Modal";
import { Skeleton } from "../../components/ui/Skeleton";
import { apiGet } from "../../lib/api/client";
import { browser } from "../../lib/browser";
import { useIntegrations } from "../settings/api";
import { useDiscordNotifications } from "./api";

export type ConnectStep = "start" | "choose" | "waiting" | "connected" | "failed";

interface GuildChoice {
  id: string;
  name: string;
  iconUrl: string | null;
  role: "Owner" | "Admin";
}

/** The server sends a reason code; only these sentences are ever shown, so a crafted link cannot show its own text. */
const REASONS: Record<string, string> = {
  not_configured: "Discord is not set up on the server yet. Add the Discord app keys to .env.",
  expired: "The sign-in with Discord expired. Try again.",
  declined: "Discord was not authorized, so nothing changed.",
  not_offered: "Choose one of the servers in the list. You need the Manage Server permission there.",
  wrong_server: "TC Bot was added to a different server than the one you chose, so it left again. Try again.",
  discord_error: "Discord did not answer as expected. Try again in a moment.",
};
const UNKNOWN_REASON = "Something went wrong on the way back from Discord. Nothing was changed.";

const PERMISSIONS = ["Read server members, channels and roles", "Add TC Bot to post go-live alerts", "Manage roles for subscriber sync", "Use moderation tools you enable"];
const TOTAL = 3;

const Steps = ({ at }: { at: number }) => (
  <div className="steps" aria-hidden="true">
    {Array.from({ length: TOTAL + 1 }, (_, i) => (
      <i key={i} className={i <= at ? "on" : undefined} />
    ))}
  </div>
);

export const authorizeDiscord = () => browser.go("/api/integrations/discord/connect");

/** Prototype connectFlow('discord'): permissions → choose a server → waiting for Discord → success or failure. */
export function ConnectDiscordFlow({ step, reason, onStep, onClose }: { step: ConnectStep; reason?: string | null; onStep: (step: ConnectStep) => void; onClose: () => void }) {
  if (step === "start") {
    return (
      <Modal
        title="Connect Discord"
        description="Server stats, roles, TC Bot alerts and moderation."
        width="narrow"
        onClose={onClose}
        footer={
          <>
            <Button variant="ghost" onClick={onClose}>
              Cancel
            </Button>
            <Button
              variant="discord"
              icon="discord"
              iconSize="sm"
              onClick={() => {
                onStep("waiting");
                authorizeDiscord();
              }}
            >
              Authorize on Discord
            </Button>
          </>
        }
      >
        <Steps at={0} />
        <div className="lbl" style={{ marginBottom: 6 }}>
          TroubleCouple Hub will be able to:
        </div>
        {PERMISSIONS.map((p) => (
          <div key={p} className="perm">
            <Icon name="check" size="sm" />
            {p}
          </div>
        ))}
        <div className="errbox info" style={{ marginTop: 14 }}>
          <Icon name="lock" />
          <div>
            <b>You stay in control</b>
            <span>You can disconnect at any time from Settings. We never post without your approval.</span>
          </div>
        </div>
      </Modal>
    );
  }
  if (step === "choose") return <ChooseServer onStep={onStep} onClose={onClose} />;
  if (step === "waiting") {
    return (
      <Modal title="Waiting for Discord" width="narrow" onClose={onClose} footer={<Button variant="ghost" onClick={onClose}>Cancel</Button>}>
        <div style={{ textAlign: "center", padding: "16px 0" }}>
          <Steps at={TOTAL} />
          <div className="spin" style={{ margin: "24px auto 18px" }} />
          <h3 style={{ fontSize: 18 }}>Waiting for Discord…</h3>
          <p className="mut" style={{ marginTop: 6 }}>
            Finish signing in on the Discord window. This page updates by itself.
          </p>
        </div>
      </Modal>
    );
  }
  if (step === "connected") return <Connected onClose={onClose} />;
  return (
    <Modal
      title="Could not connect Discord"
      width="narrow"
      onClose={onClose}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          <Button variant="primary" icon="refresh" iconSize="sm" onClick={authorizeDiscord}>
            Try again
          </Button>
        </>
      }
    >
      <div className="errbox">
        <Icon name="alert" />
        <div>
          <b>Discord was not connected</b>
          <span>{(reason && REASONS[reason]) || UNKNOWN_REASON}</span>
        </div>
      </div>
    </Modal>
  );
}

function ChooseServer({ onStep, onClose }: { onStep: (step: ConnectStep) => void; onClose: () => void }) {
  const guilds = useQuery({ queryKey: ["discord", "guilds"], queryFn: ({ signal }) => apiGet<GuildChoice[]>("/api/integrations/discord/guilds", signal), retry: false });
  const [picked, setPicked] = useState<string | null>(null);
  const chosen = picked ?? guilds.data?.[0]?.id ?? null;
  return (
    <Modal
      title="Choose a server"
      description="Only servers where you have Manage Server permission are listed."
      width="narrow"
      onClose={onClose}
      footer={
        <>
          <Button variant="ghost" onClick={() => onStep("start")}>
            Back
          </Button>
          <Button
            variant="discord"
            disabled={!chosen}
            onClick={() => {
              if (!chosen) return;
              onStep("waiting");
              browser.go(`/api/integrations/discord/install?guildId=${encodeURIComponent(chosen)}`);
            }}
          >
            Add TC Bot
          </Button>
        </>
      }
    >
      <div className="frm">
        <Steps at={1} />
        {guilds.error ? (
          <div className="errbox">
            <Icon name="alert" />
            <div>
              <b>Could not list your servers</b>
              <span>{guilds.error.message}</span>
            </div>
          </div>
        ) : !guilds.data ? (
          <Skeleton style={{ height: 120 }} />
        ) : guilds.data.length === 0 ? (
          <p className="mut">You do not have Manage Server permission on any server. Ask the server owner to connect it.</p>
        ) : (
          guilds.data.map((g) => (
            <label key={g.id} className="opt">
              <input type="radio" name="srv" checked={chosen === g.id} onChange={() => setPicked(g.id)} aria-label={`${g.name}, you are ${g.role}`} />
              {g.iconUrl ? (
                <img className="ilogo" src={g.iconUrl} alt="" style={{ width: 40, height: 40 }} />
              ) : (
                <span className="ilogo" style={{ width: 40, height: 40, background: "#3b3f8f" }}>
                  {g.name.slice(0, 1)}
                </span>
              )}
              <span className="tx">
                <b>{g.name}</b>
                <span>You are {g.role}</span>
              </span>
            </label>
          ))
        )}
      </div>
    </Modal>
  );
}

function Connected({ onClose }: { onClose: () => void }) {
  const server = useIntegrations().data?.find((i) => i.provider === "discord")?.accountName ?? "your server";
  const settings = useDiscordNotifications(true).data;
  const channel = settings?.channels.find((c) => c.id === settings.goLiveChannelId)?.name;
  return (
    <Modal title="Discord connected" width="narrow" onClose={onClose} footer={<Button variant="primary" onClick={onClose}>Done</Button>}>
      <div style={{ textAlign: "center", padding: "12px 0" }}>
        <Steps at={TOTAL} />
        <span className="eic" style={{ width: 64, height: 64, borderRadius: 18, display: "grid", placeItems: "center", margin: "20px auto 16px", background: "color-mix(in srgb,var(--ok) 15%,transparent)", color: "#6ee29a" }}>
          <Icon name="check" size="lg" />
        </span>
        <p className="mut" style={{ marginTop: 6 }}>
          {channel ? `TC Bot joined ${server}. Go-live alerts will post in #${channel}.` : `TC Bot joined ${server}. Pick a channel for go-live alerts on the Discord page.`}
        </p>
      </div>
    </Modal>
  );
}
