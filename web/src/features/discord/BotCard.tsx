import { useState } from "react";
import { Button } from "../../components/ui/Button";
import { Card, CardHeader } from "../../components/ui/Card";
import { Icon } from "../../components/ui/Icon";
import { Modal } from "../../components/ui/Modal";
import { Skeleton } from "../../components/ui/Skeleton";
import { useToast } from "../../components/ui/Toast";
import { useDiscordBot, useDiscordLogs, useRestartBot, useSetModules, type DiscordModules } from "./api";

const MODULES: [keyof DiscordModules, string][] = [
  ["goLiveAlerts", "Go-live alerts"],
  ["clipFeed", "Clip feed to #clips"],
  ["welcomeMessages", "Welcome messages"],
  ["subscriberRoleSync", "Subscriber role sync"],
  ["birthdayShoutouts", "Birthday shout-outs"],
];

/** Whole days since an instant (the bot's uptime). */
const daysSince = (iso: string, now = new Date()) => Math.max(0, Math.floor((now.getTime() - Date.parse(iso)) / 864e5));

const STATE_LABEL = { online: "Online", connecting: "Connecting", offline: "Offline" } as const;

const LOG_LABEL: Record<string, string> = {
  "discord.bot_restarted": "Bot restarted",
  "discord.module_changed": "Module changed",
  "discord.notifications_changed": "Stream notifications changed",
  "discord.moderation_changed": "Moderation tools changed",
  "discord.announcement_posted": "Announcement posted",
  "discord.announcement_failed": "Announcement failed",
  "discord.caps_deleted": "Deleted a message in capitals",
  "discord.raid_locked": "Locked new joins during a raid",
  "discord.alert_skipped": "Go-live alert skipped",
  "discord.clip_shared": "Clip shared",
};

/** Prototype "TC Bot" card: status, version, uptime and latency, the module switches, Restart and View logs (D13). */
export function BotCard() {
  const toast = useToast();
  const { data: bot } = useDiscordBot(true);
  const setModules = useSetModules();
  const restart = useRestartBot();
  const [logs, setLogs] = useState(false);
  if (!bot) {
    return (
      <Card>
        <Skeleton style={{ height: 260 }} />
      </Card>
    );
  }

  const upDays = bot.upSince ? daysSince(bot.upSince) : null;
  const detail = [`v${bot.version}`, upDays !== null ? `up ${upDays} days` : "not connected", bot.latencyMs !== null ? `${bot.latencyMs} ms latency` : null].filter(Boolean).join(" · ");

  const toggle = (key: keyof DiscordModules, label: string, on: boolean) =>
    setModules.mutate(
      { [key]: on },
      {
        onSuccess: () => toast({ kind: "ok", title: `${label} ${on ? "enabled" : "paused"}`, body: "TC Bot picked up the change." }),
        onError: (e) => toast({ kind: "err", title: `Could not change ${label.toLowerCase()}`, body: e.message }),
      },
    );

  return (
    <Card>
      <CardHeader title="TC Bot" action={<span className={`bd ${bot.state} d`}>{STATE_LABEL[bot.state]}</span>} />
      <div className="botcard" style={{ marginBottom: 14 }}>
        <span className="nico" style={{ width: 48, height: 48, borderRadius: 14, background: "#5865f2", color: "#fff" }}>
          <Icon name="bot" size="lg" />
        </span>
        <div>
          <b>{bot.username ?? "TC Bot"}</b>
          <div className="dim" style={{ fontSize: 13 }}>
            {detail}
          </div>
        </div>
      </div>
      {MODULES.map(([key, label]) => {
        const later = key === "birthdayShoutouts";
        return (
          <div key={key} className="setrow" style={{ padding: "10px 0" }}>
            <div className="tx">
              <b style={{ fontWeight: 500 }}>{label}</b>
              {later && <span data-added="coming-later">Coming later</span>}
            </div>
            <label className="sw" title={later ? "Coming later" : undefined}>
              <input type="checkbox" role="switch" aria-label={label} checked={bot.modules[key]} disabled={later} onChange={(e) => toggle(key, label, e.target.checked)} />
              <span className="tr" />
            </label>
          </div>
        );
      })}
      <div className="row" style={{ marginTop: 12 }}>
        <Button
          size="sm"
          icon="refresh"
          loading={restart.isPending}
          onClick={() =>
            restart.mutate(undefined, {
              onSuccess: () => toast({ kind: "ok", title: "TC Bot restarted", body: "It reconnects to Discord in a few seconds." }),
              onError: (e) => toast({ kind: "err", title: "Could not restart TC Bot", body: e.message }),
            })
          }
        >
          Restart bot
        </Button>
        <Button size="sm" variant="ghost" onClick={() => setLogs(true)}>
          View logs
        </Button>
      </div>
      {logs && <BotLogs onClose={() => setLogs(false)} />}
    </Card>
  );
}

function BotLogs({ onClose }: { onClose: () => void }) {
  const { data } = useDiscordLogs(true);
  return (
    <Modal title="TC Bot logs" description="What TC Bot did recently. Message text is never stored." onClose={onClose} footer={<Button variant="primary" onClick={onClose}>Done</Button>}>
      {!data ? (
        <Skeleton style={{ height: 120 }} />
      ) : data.length === 0 ? (
        <p className="mut">Nothing yet. Actions show up here as TC Bot works.</p>
      ) : (
        data.map((l, i) => (
          <div key={i} className="msg">
            <div className="mb">
              <b>{LOG_LABEL[l.action] ?? l.action}</b>
              <small>{new Date(l.at).toLocaleString("en-GB", { dateStyle: "medium", timeStyle: "short" })}</small>
            </div>
          </div>
        ))
      )}
    </Modal>
  );
}
