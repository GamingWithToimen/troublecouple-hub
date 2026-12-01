import { useState } from "react";
import { Link } from "react-router";
import { fmt } from "../../components/data/LineChart";
import { Avatar } from "../../components/ui/Avatar";
import { Button } from "../../components/ui/Button";
import { Card, CardHeader } from "../../components/ui/Card";
import { EmptyState } from "../../components/ui/EmptyState";
import { Icon } from "../../components/ui/Icon";
import { SegmentedControl } from "../../components/ui/SegmentedControl";
import { Skeleton } from "../../components/ui/Skeleton";
import { useToast } from "../../components/ui/Toast";
import { useSession } from "../auth/api";
import { MONTH_LONG } from "../streams/format";
import { useDiscordChannels, useDiscordConnected, useDiscordRecent, useDiscordRoles, useDiscordServer, type DiscordChannelGroup, type DiscordRole } from "./api";
import { BotCard } from "./BotCard";
import { ModerationTools } from "./ModerationTools";
import { NotificationSettings } from "./NotificationSettings";
import { RoleModal } from "./RoleModal";

/** "9m ago", "2h ago", "3d ago" (prototype ago()). */
export const ago = (iso: string, now = Date.now()) => {
  const m = Math.max(0, Math.round((now - Date.parse(iso)) / 6e4));
  return m < 60 ? `${m}m ago` : m < 1440 ? `${Math.round(m / 60)}h ago` : `${Math.round(m / 1440)}d ago`;
};

/** Starts the Discord connect flow (Task 9 shows the steps first). */
export const startDiscordConnect = () => window.location.assign("/settings/integrations?discord=start");

/** The Discord page (prototype P.discord). */
export function DiscordPage() {
  const connected = useDiscordConnected();
  if (!connected) return <ConnectPrompt />;
  return (
    <>
      <ServerHeader />
      <div className="g c84" style={{ alignItems: "start" }}>
        <NotificationSettings />
        <BotCard />
      </div>
      <div className="g c3" style={{ alignItems: "start" }}>
        <ChannelsCard />
        <RecentMessages />
        <RolesCard />
      </div>
      <ModerationTools />
    </>
  );
}

function ConnectPrompt() {
  return (
    <section className="card empty" style={{ padding: "64px 24px" }}>
      <span className="eic" style={{ background: "rgba(88,101,242,.16)", color: "#9aa3ff", borderColor: "rgba(88,101,242,.35)" }}>
        <Icon name="discord" size="lg" />
      </span>
      <h4>Connect your Discord server</h4>
      <p>Link TroubleCouple Hub to your server to see members and channels, sync subscriber roles and post go-live alerts automatically.</p>
      <div className="row" style={{ justifyContent: "center" }}>
        <Button variant="discord" size="lg" icon="discord" onClick={startDiscordConnect}>
          Connect Discord
        </Button>
        <Link className="btn lg" to="/settings/integrations">
          All integrations
        </Link>
      </div>
      <p className="dim" style={{ fontSize: 13 }}>
        You need the Manage Server permission. Takes about a minute.
      </p>
    </section>
  );
}

function ServerHeader() {
  const { data: s } = useDiscordServer(true);
  if (!s) return <Skeleton style={{ height: 112 }} />;
  const created = new Date(s.createdAt);
  return (
    <section className="card srv">
      {s.iconUrl ? (
        <img className="srvic" src={s.iconUrl} alt="" />
      ) : (
        <svg className="srvic" aria-hidden="true">
          <use href="#logo" />
        </svg>
      )}
      <div className="tx">
        <h3>{s.name}</h3>
        <p className="mut" style={{ marginTop: 4 }}>
          Server boost level {s.boostTier} · {s.boostCount} boosts · created {MONTH_LONG[created.getUTCMonth()]} {created.getUTCFullYear()}
        </p>
      </div>
      <div className="srvstats">
        {(
          [
            [fmt(s.members), "Members"],
            [fmt(s.online), "Online now"],
            [`+${fmt(s.joinedThisWeek)}`, "Joined this week"],
            [fmt(s.leftThisWeek), "Left this week"],
          ] as const
        ).map(([v, l]) => (
          <div key={l}>
            <b>{v}</b>
            <span>{l}</span>
          </div>
        ))}
      </div>
      <a className="btn" href={`https://discord.com/channels/${s.guildId}`} target="_blank" rel="noreferrer">
        <Icon name="share" />
        Open in Discord
      </a>
    </section>
  );
}

type ChannelOrder = "active" | "server";
type ChannelRow = DiscordChannelGroup["channels"][number];

/** Only channels with something going on today: messages, or people in voice. */
const busy = (voice: boolean) => (c: ChannelRow) => (voice ? c.inVoice > 0 : c.messagesToday > 0);

/**
 * "Channels": the busiest channel on top by default (text by messages today, then voice by people in it), or the
 * server's own order with its categories. Channels where nothing happened today are left out.
 */
/** localStorage can be blocked (private mode, policies); the choice then lasts for the visit only. */
const readStored = (key: string) => {
  try {
    return localStorage.getItem(key);
  } catch {
    return null;
  }
};
const writeStored = (key: string, value: string) => {
  try {
    localStorage.setItem(key, value);
  } catch {
    // Not remembered; the switch still works.
  }
};

function ChannelsCard() {
  const { data } = useDiscordChannels(true);
  const [order, setOrder] = useState<ChannelOrder>(() => (readStored("discord.channelOrder") === "server" ? "server" : "active"));
  const choose = (o: ChannelOrder) => {
    setOrder(o);
    writeStored("discord.channelOrder", o);
  };
  const groups = (data ?? [])
    .map((g) => ({ ...g, channels: g.channels.filter(busy(g.voice)) }))
    .filter((g) => g.channels.length > 0);
  const shown: DiscordChannelGroup[] =
    order === "server"
      ? groups
      : [
          { category: "Text", voice: false, channels: groups.filter((g) => !g.voice).flatMap((g) => g.channels).sort((a, b) => b.messagesToday - a.messagesToday) },
          { category: "Voice", voice: true, channels: groups.filter((g) => g.voice).flatMap((g) => g.channels).sort((a, b) => b.inVoice - a.inVoice) },
        ].filter((g) => g.channels.length > 0);
  return (
    <Card>
      <CardHeader title="Channels" subtitle="Messages today" />
      <div data-added style={{ marginBottom: 12 }}>
        <SegmentedControl<ChannelOrder>
          label="Channel order"
          value={order}
          options={[
            ["active", "Most active"],
            ["server", "Server order"],
          ]}
          onChange={choose}
        />
      </div>
      {!data ? (
        <Skeleton style={{ height: 200 }} />
      ) : shown.length === 0 ? (
        <EmptyState icon="hash" title="No messages yet today" className="sm">
          Channels show up here once someone posts or joins voice today.
        </EmptyState>
      ) : (
        shown.map((g) => (
          <div key={g.category}>
            <div className="ccat">{g.category}</div>
            {g.channels.map((c) => (
              <div key={c.id} className="chan">
                <Icon name={g.voice ? "vol" : "hash"} size="sm" />
                <b>{c.name}</b>
                {g.voice ? (
                  <small>{`${c.inVoice} in voice`}</small>
                ) : (
                  <>
                    <span className="act">
                      <i style={{ width: `${c.share}%` }} />
                    </span>
                    <small className="num">{fmt(c.messagesToday)}</small>
                  </>
                )}
              </div>
            ))}
          </div>
        ))
      )}
    </Card>
  );
}

function RecentMessages() {
  const { data } = useDiscordRecent(true);
  return (
    <Card>
      <CardHeader title="Recent messages" action={<span className="dim" style={{ fontSize: 13 }}>All channels</span>} />
      {!data ? (
        <Skeleton style={{ height: 200 }} />
      ) : data.length === 0 ? (
        <p className="mut" style={{ fontSize: 14 }}>
          New messages appear here while TC Bot is online.
        </p>
      ) : (
        data.map((m, i) => (
          <div key={i} className="msg">
            {m.bot ? (
              <span className="av sm" style={{ background: "#5865f2" }}>
                <Icon name="bot" size="sm" />
              </span>
            ) : (
              <Avatar name={m.author} size="sm" />
            )}
            <div className="mb">
              <b>{m.author}</b>
              {m.bot && (
                <span className="bot" style={{ fontSize: 11, background: "#5865f2", color: "#fff", padding: "0 5px", borderRadius: 4, fontWeight: 600, marginRight: 6 }}>
                  BOT
                </span>
              )}
              <small>
                #{m.channel} · {ago(m.at)}
              </small>
              <p>{m.text}</p>
            </div>
          </div>
        ))
      )}
    </Card>
  );
}

function RolesCard() {
  const { data } = useDiscordRoles(true);
  const me = useSession().data;
  const toast = useToast();
  const [editing, setEditing] = useState<DiscordRole | "new" | null>(null);
  // Roles from the hub need discord.write (owner and co-owner always have it).
  const writer = !!me && (me.user.teamRole !== "moderator" || me.permissions.includes("discord.write"));
  return (
    <Card>
      <CardHeader
        title="Roles"
        action={
          writer && (
            <Button size="sm" variant="ghost" icon="plus" iconSize="sm" data-added="" onClick={() => setEditing("new")}>
              New role
            </Button>
          )
        }
      />
      {!data ? (
        <Skeleton style={{ height: 200 }} />
      ) : (
        data.map((r) => {
          const body = (
            <>
              <i style={{ background: r.color }} />
              <b>{r.name}</b>
              {r.syncedWithTwitch && <span className="bd acc">Synced with Twitch</span>}
              <span className="dim num" style={{ fontSize: 13, minWidth: 44, textAlign: "right", marginLeft: "auto" }}>
                {fmt(r.members)}
              </span>
            </>
          );
          // Managed roles (bots, Twitch Subscriber) belong to Discord: shown, not editable.
          return writer && !r.managed ? (
            <button key={r.id} type="button" className="role" data-added="" style={{ width: "100%", background: "none", border: 0, color: "inherit", cursor: "pointer", textAlign: "left" }} onClick={() => setEditing(r)}>
              {body}
            </button>
          ) : (
            <div key={r.id} className="role">
              {body}
            </div>
          );
        })
      )}
      {editing && (
        <RoleModal
          role={editing === "new" ? null : editing}
          onClose={() => setEditing(null)}
          onDone={(title, body) => {
            setEditing(null);
            toast({ kind: "ok", title, body });
          }}
        />
      )}
    </Card>
  );
}
