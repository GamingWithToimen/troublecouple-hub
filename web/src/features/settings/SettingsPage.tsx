import { useQueryClient } from "@tanstack/react-query";
import { useEffect, useState, type FormEvent, type ReactNode } from "react";
import { NavLink, Navigate, useNavigate, useParams, useSearchParams } from "react-router";
import { Alert } from "../../components/ui/Alert";
import { Avatar } from "../../components/ui/Avatar";
import { Badge } from "../../components/ui/Badge";
import { Button } from "../../components/ui/Button";
import { Card, CardHeader } from "../../components/ui/Card";
import { Icon, type IconName } from "../../components/ui/Icon";
import { SegmentedControl } from "../../components/ui/SegmentedControl";
import { Skeleton } from "../../components/ui/Skeleton";
import { Switch } from "../../components/ui/Switch";
import { Tag } from "../../components/ui/Tag";
import { Select, TextField } from "../../components/ui/TextField";
import { useToast } from "../../components/ui/Toast";
import { usePreferences, type Accent, type Density } from "../../hooks/usePreferences";
import { ApiError } from "../../lib/api/client";
import { TEAM_ROLE_LABEL, useSession } from "../auth/api";
import { useDisconnectDiscord, useSyncDiscord } from "../discord/api";
import { ConnectDiscordFlow, type ConnectStep } from "../discord/ConnectDiscordFlow";
import { DisconnectDiscord } from "../discord/DisconnectDiscord";
import { useWorkspace } from "../workspace/api";
import { DeleteWorkspaceModal } from "./DeleteWorkspaceModal";
import { IntegrationCard, PROVIDERS } from "./IntegrationCard";
import {
  connectTwitch,
  useDeleteWorkspace,
  useDisconnectTwitch,
  useDmCandidates,
  useIntegrations,
  useRestoreTwitch,
  useSyncTwitch,
  useNotificationPreferences,
  useProfile,
  useSaveNotifications,
  useSaveProfile,
  useTeam,
  type DmRecipient,
  type NotificationPreferences,
  type Profile,
  type ProfileInput,
} from "./api";

const TABS: [string, string, IconName][] = [
  ["profile", "Profile", "user"],
  ["integrations", "Integrations", "link"],
  ["notifications", "Notifications", "bell"],
  ["appearance", "Appearance", "sparkle"],
  ["account", "Account", "lock"],
];

/** Settings with the prototype's sub navigation; each tab is its own address (/settings/:tab). */
export function SettingsPage() {
  const { tab = "profile" } = useParams();
  if (!TABS.some(([key]) => key === tab)) return <Navigate to="/settings/profile" replace />;

  return (
    <div className="setwrap">
      <nav className="subnav" aria-label="Settings sections">
        {TABS.map(([key, label, icon]) => (
          <NavLink key={key} to={`/settings/${key}`} className={({ isActive }) => (isActive ? "on" : undefined)}>
            <Icon name={icon} size="sm" />
            {label}
          </NavLink>
        ))}
      </nav>
      <div className="stackc">
        {tab === "profile" && <ProfileTab />}
        {tab === "integrations" && <IntegrationsTab />}
        {tab === "notifications" && <NotificationsTab />}
        {tab === "appearance" && <AppearanceTab />}
        {tab === "account" && <AccountTab />}
      </div>
    </div>
  );
}

function Loading({ error, onRetry }: { error?: Error | null; onRetry: () => void }) {
  if (error) {
    return (
      <Alert tone="error" title="Could not load this section" action={<Button size="sm" onClick={onRetry}>Try again</Button>}>
        {error.message}
      </Alert>
    );
  }
  return (
    <Card>
      <Skeleton style={{ height: 18, width: "40%" }} />
      <Skeleton style={{ height: 120, marginTop: 16 }} />
    </Card>
  );
}

const TIME_ZONES: [string, string][] = [
  ["Europe/Amsterdam", "Europe/Amsterdam (CET)"],
  ["Europe/London", "Europe/London (GMT)"],
];

function ProfileTab() {
  const profile = useProfile();
  if (!profile.data) return <Loading error={profile.error} onRetry={() => void profile.refetch()} />;
  // Keyed on the saved version so the form starts over from what the server stored.
  return <ProfileForm key={JSON.stringify(profile.data)} profile={profile.data} />;
}

function ProfileForm({ profile }: { profile: Profile }) {
  const save = useSaveProfile();
  const toast = useToast();
  const initial: ProfileInput = { displayName: profile.displayName, bio: profile.bio, language: profile.language, timeZone: profile.timeZone, pronouns: profile.pronouns ?? "" };
  const [form, setForm] = useState(initial);
  const errors = save.error instanceof ApiError ? (save.error.errors ?? {}) : {};
  const set = (field: keyof ProfileInput) => (e: { target: { value: string } }) => setForm({ ...form, [field]: e.target.value });
  const zones = TIME_ZONES.some(([z]) => z === form.timeZone) ? TIME_ZONES : [...TIME_ZONES, [form.timeZone, form.timeZone] as [string, string]];

  const submit = (e: FormEvent) => {
    e.preventDefault();
    save.mutate(form, { onSuccess: () => toast({ kind: "ok", title: "Profile saved", body: "Your team sees the new details right away." }) });
  };

  return (
    <Card>
      <CardHeader title="Profile" subtitle="Shown to your team and in Discord announcements" />
      <div className="row" style={{ gap: 18, marginBottom: 22 }}>
        {profile.avatarUrl ? (
          <img className="av lg" src={profile.avatarUrl} alt="" />
        ) : (
          <Avatar name={profile.displayName} size="lg" background="linear-gradient(135deg,#7c3aed,#2563eb)" />
        )}
        <div>
          <b>Profile picture</b>
          {/* D26: always the Twitch picture, no upload in v1. */}
          <p className="dim" style={{ fontSize: 13 }}>
            Synced from Twitch. Change it on Twitch and it updates the next time you sign in.
          </p>
        </div>
      </div>
      <form className="frm" onSubmit={submit} noValidate>
        {save.error && !(save.error instanceof ApiError && save.error.errors) && (
          <Alert tone="error" title="Could not save">
            {save.error.message}
          </Alert>
        )}
        <div className="two">
          <TextField label="Display name" value={form.displayName} onChange={set("displayName")} maxLength={25} error={errors.displayName?.[0]} />
          <TextField label="Twitch handle" value={profile.twitchLogin ?? ""} disabled hint="Change your handle on Twitch" />
        </div>
        <div className="fld">
          <label htmlFor="bio">Bio</label>
          <textarea className="in" id="bio" value={form.bio} onChange={set("bio")} maxLength={300} aria-invalid={Boolean(errors.bio)} />
          {errors.bio ? (
            <span className="msg" style={{ display: "flex" }}>
              <Icon name="alert" size="sm" />
              {errors.bio[0]}
            </span>
          ) : (
            <span className="hint">Shown to your team · 300 characters max</span>
          )}
        </div>
        <div className="three">
          <Select label="Language" value={form.language} onChange={set("language")} options={[["en", "English"]]} hint="Nederlands follows later" error={errors.language?.[0]} />
          <Select label="Time zone" value={form.timeZone} onChange={set("timeZone")} options={zones} error={errors.timeZone?.[0]} />
          <TextField label="Pronouns" value={form.pronouns} onChange={set("pronouns")} placeholder="Optional" maxLength={20} error={errors.pronouns?.[0]} />
        </div>
        <div className="row" style={{ justifyContent: "flex-end" }}>
          <Button
            variant="ghost"
            onClick={() => {
              setForm(initial);
              save.reset();
            }}
          >
            Cancel
          </Button>
          <Button variant="primary" type="submit" disabled={save.isPending}>
            Save changes
          </Button>
        </div>
      </form>
    </Card>
  );
}

/** Twitch actions on its card: Sync now, Disconnect with Undo (D16), Reconnect through the sign-in flow. */
function useTwitchCardActions() {
  const toast = useToast();
  const sync = useSyncTwitch();
  const disconnect = useDisconnectTwitch();
  const restore = useRestoreTwitch();
  return {
    busy: sync.isPending || disconnect.isPending,
    handlers: {
      onConnect: connectTwitch,
      onSync: () =>
        sync.mutate(undefined, {
          onSuccess: (card) =>
            card.state === "connected"
              ? toast({ kind: "ok", title: "Twitch synced", body: "Your token is valid and the hub is up to date." })
              : toast({ kind: "err", title: "Twitch needs attention", body: card.lastErrorMessage ?? "Reconnect Twitch to continue." }),
          onError: (e) => toast({ kind: "err", title: "Could not reach Twitch", body: e.message }),
        }),
      onDisconnect: () =>
        disconnect.mutate(undefined, {
          onSuccess: () =>
            toast({
              kind: "info",
              title: "Twitch disconnected",
              body: "Schedule changes no longer reach Twitch.",
              undo: () => restore.mutate(undefined, { onError: (e) => toast({ kind: "err", title: "Could not undo", body: e.message }) }),
            }),
          onError: (e) => toast({ kind: "err", title: "Could not disconnect", body: e.message }),
        }),
    },
  };
}

/** Discord actions on its card: the connect flow (?discord=start|choose|connected|failed), Sync now, Disconnect. */
function useDiscordCardActions() {
  const toast = useToast();
  const client = useQueryClient();
  const [params, setParams] = useSearchParams();
  const sync = useSyncDiscord();
  const disconnect = useDisconnectDiscord();
  const [disconnecting, setDisconnecting] = useState(false);
  const fromUrl = params.get("discord") as ConnectStep | null;
  const [step, setStep] = useState<ConnectStep | null>(fromUrl);
  const close = () => {
    setStep(null);
    if (params.has("discord")) {
      const next = new URLSearchParams(params);
      next.delete("discord");
      next.delete("reason");
      setParams(next, { replace: true });
    }
  };

  // Back from Discord with the bot installed: the session and every Discord query are stale now.
  useEffect(() => {
    if (fromUrl === "connected") {
      void client.invalidateQueries({ queryKey: ["session"] });
      void client.invalidateQueries({ queryKey: ["/api/integrations"] });
    }
  }, [fromUrl, client]);

  const modals = (
    <>
      {step && <ConnectDiscordFlow step={step} reason={params.get("reason")} onStep={setStep} onClose={close} />}
      {disconnecting && (
        <DisconnectDiscord
          busy={disconnect.isPending}
          onClose={() => setDisconnecting(false)}
          onConfirm={(leaveServer) =>
            disconnect.mutate(leaveServer, {
              onSuccess: () => {
                setDisconnecting(false);
                toast({ kind: "info", title: "Discord disconnected", body: "The Discord page now shows a connect prompt." });
              },
              onError: (e) => toast({ kind: "err", title: "Could not disconnect", body: e.message }),
            })
          }
        />
      )}
    </>
  );

  return {
    busy: sync.isPending || disconnect.isPending,
    modals,
    handlers: {
      onConnect: () => setStep("start"),
      onSync: () =>
        sync.mutate(undefined, {
          onSuccess: (card) =>
            card.state === "connected"
              ? toast({ kind: "ok", title: "Discord synced", body: "Channels, roles and member counts are up to date." })
              : toast({ kind: "err", title: "Discord needs attention", body: card.lastErrorMessage ?? "Reconnect Discord to continue." }),
          onError: (e) => toast({ kind: "err", title: "Could not reach Discord", body: e.message }),
        }),
      onDisconnect: () => setDisconnecting(true),
    },
  };
}

function IntegrationsTab() {
  const integrations = useIntegrations();
  const twitch = useTwitchCardActions();
  const discord = useDiscordCardActions();
  return (
    <Card>
      <CardHeader title="Integrations" subtitle="Connect the platforms TroubleCouple Hub reads from and posts to" />
      {discord.modals}
      <div className="legend" style={{ marginBottom: 16 }}>
        {(["connected", "disconnected", "error", "unavailable"] as const).map((s) => (
          <span key={s}>
            <Badge status={s} />
          </span>
        ))}
      </div>
      {integrations.data ? (
        <div className="stackc" style={{ gap: 12 }}>
          {integrations.data
            .filter((i) => i.provider in PROVIDERS)
            .map((i) => (
              <IntegrationCard
                key={i.provider}
                provider={i.provider}
                state={i.state}
                accountName={i.accountName}
                permissionCount={i.permissionCount}
                errorMessage={i.lastErrorMessage}
                lastSyncAt={i.lastSyncAt}
                busy={i.provider === "discord" ? discord.busy : twitch.busy}
                {...(i.provider === "twitch" ? twitch.handlers : i.provider === "discord" ? discord.handlers : {})}
              />
            ))}
        </div>
      ) : (
        <Loading error={integrations.error} onRetry={() => void integrations.refetch()} />
      )}
    </Card>
  );
}

const EVENT_LABELS: Record<string, string> = {
  stream_starts_soon: "Stream starts in 30 minutes",
  new_follower: "New follower",
  new_subscriber: "New subscriber or gifted subs",
  new_clip: "New clip of your stream",
  automod_held: "AutoMod held a message",
  session_joined: "Someone joins your gaming session",
  integration_attention: "Integration needs attention",
  weekly_report: "Weekly performance report",
};

function NotificationsTab() {
  const prefs = useNotificationPreferences();
  if (!prefs.data) return <Loading error={prefs.error} onRetry={() => void prefs.refetch()} />;
  return <NotificationsForm key={JSON.stringify(prefs.data)} prefs={prefs.data} />;
}

function NotificationsForm({ prefs }: { prefs: NotificationPreferences }) {
  const [events, setEvents] = useState(prefs.events);
  const [quiet, setQuiet] = useState(prefs.quietHoursEnabled);
  const [recipients, setRecipients] = useState(prefs.dmRecipients ?? []);
  const save = useSaveNotifications();
  const toast = useToast();
  const toggle = (event: string, channel: "inApp" | "discordDm", on: boolean) => setEvents(events.map((r) => (r.event === event ? { ...r, [channel]: on } : r)));

  const cell = (label: string, checked: boolean, onChange?: (on: boolean) => void): ReactNode => (
    <td>
      <input type="checkbox" className="chk" aria-label={label} checked={checked} disabled={!onChange} onChange={(e) => onChange?.(e.target.checked)} />
    </td>
  );

  return (
    <Card>
      <CardHeader title="Notifications" subtitle="Choose where each update reaches you" />
      <div className="tw">
        <table className="matrix">
          <thead>
            <tr>
              <th>Event</th>
              <th>In-app</th>
              <th>Email</th>
              <th>Discord DM</th>
            </tr>
          </thead>
          <tbody>
            {events.map((r) => {
              const label = EVENT_LABELS[r.event] ?? r.event;
              return (
                <tr key={r.event}>
                  <td>{label}</td>
                  {cell(`${label}, In-app`, r.inApp, (on) => toggle(r.event, "inApp", on))}
                  {/* D18b: no email in v1; the column stays so the layout matches the prototype. */}
                  {cell(`${label}, Email`, false)}
                  {cell(`${label}, Discord DM`, r.discordDm, (on) => toggle(r.event, "discordDm", on))}
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      <p className="dim" style={{ fontSize: 13, marginTop: 10 }}>
        Email notifications are not available yet.
      </p>
      <div className="sep" />
      <DmRecipients value={recipients} onChange={setRecipients} />
      <div className="sep" />
      <div className="setrow">
        <div className="tx">
          <b>Quiet hours</b>
          <span>
            No push or Discord DMs between {prefs.quietHoursStart} and {prefs.quietHoursEnd}
          </span>
        </div>
        <Switch label={<span className="sr">Quiet hours</span>} checked={quiet} onChange={setQuiet} />
      </div>
      {save.error && (
        <Alert tone="error" title="Could not save">
          {save.error.message}
        </Alert>
      )}
      <div className="row" style={{ justifyContent: "flex-end", marginTop: 8 }}>
        <Button
          variant="primary"
          disabled={save.isPending}
          onClick={() =>
            save.mutate({ events, quietHoursEnabled: quiet, dmRecipientIds: recipients.map((r) => r.discordUserId) }, { onSuccess: () => toast({ kind: "ok", title: "Notification settings saved", body: "Changes apply to new notifications." }) })
          }
        >
          Save preferences
        </Button>
      </div>
    </Card>
  );
}

/** D33: the hub has one shared account, so the team picks which server members get its DMs. */
function DmRecipients({ value, onChange }: { value: DmRecipient[]; onChange: (v: DmRecipient[]) => void }) {
  const [q, setQ] = useState("");
  const found = useDmCandidates(q.trim());
  const list = (found.data ?? []).filter((m) => !value.some((v) => v.discordUserId === m.discordUserId));
  return (
    <div data-added="dm-recipients">
      <div className="row" style={{ gap: 8, flexWrap: "wrap", marginBottom: 8 }}>
        {value.map((r) => (
          <Tag key={r.discordUserId} onRemove={() => onChange(value.filter((v) => v !== r))}>
            {r.name}
          </Tag>
        ))}
        {value.length === 0 && <span className="dim">Nobody gets Discord DMs yet.</span>}
      </div>
      {value.length < 2 && (
        <TextField label="Send Discord DMs to" type="search" icon="search" hint="At most 2 members of your Discord server" value={q} onChange={(e) => setQ(e.target.value)} />
      )}
      {value.length < 2 &&
        q.trim() !== "" &&
        (found.data && list.length === 0 ? (
          <p className="mut">Nobody else called &quot;{q.trim()}&quot; on Discord.</p>
        ) : (
          list.map((m) => (
            <div key={m.discordUserId} className="li">
              <Avatar name={m.name} size="sm" />
              <div className="tx">
                <b>{m.name}</b>
              </div>
              <Button
                size="sm"
                aria-label={`Add ${m.name}`}
                onClick={() => {
                  onChange([...value, m]);
                  setQ("");
                }}
              >
                Add
              </Button>
            </div>
          ))
        ))}
    </div>
  );
}

const THEME_OPTIONS = [
  ["midnight", "Midnight", "#08080c", "#15151d"],
  ["oled", "OLED black", "#000", "#0d0d12"],
  ["light", "Light (coming soon)", "#f4f4f8", "#fff"],
] as const;
const ACCENT_OPTIONS: [Accent, string, string][] = [
  ["purple", "#8b5cf6", "Purple"],
  ["blue", "#3b82f6", "Electric blue"],
  ["cyan", "#0ea5e9", "Cyan"],
  ["magenta", "#c026d3", "Magenta"],
];

/** Changes apply instantly and are saved for this user by PreferencesSync. */
function AppearanceTab() {
  const { preferences, update } = usePreferences();
  return (
    <Card>
      <CardHeader title="Appearance" subtitle="Changes preview instantly" />
      <div className="lbl" style={{ marginBottom: 10 }}>
        Theme
      </div>
      <div className="themeopt">
        {THEME_OPTIONS.map(([key, label, a, b]) => (
          <button
            key={key}
            type="button"
            className={preferences.theme === key ? "on" : undefined}
            disabled={key === "light"}
            onClick={() => key !== "light" && update({ theme: key })}
          >
            <span className="pv" style={{ background: a }}>
              <i style={{ background: b }} />
              <i style={{ background: b }} />
            </span>
            {label}
          </button>
        ))}
      </div>
      <div className="sep" />
      <div className="lbl" style={{ marginBottom: 10 }}>
        Accent colour
      </div>
      <div className="swatches">
        {ACCENT_OPTIONS.map(([key, color, label]) => (
          <button key={key} type="button" className={preferences.accent === key ? "on" : undefined} style={{ background: color }} data-tip={label} aria-label={label} onClick={() => update({ accent: key })}>
            {preferences.accent === key && <Icon name="check" size="sm" />}
          </button>
        ))}
      </div>
      <div className="sep" />
      <div className="setrow">
        <div className="tx">
          <b>Density</b>
          <span>Compact reduces padding in cards and tables</span>
        </div>
        <SegmentedControl<Density>
          label="Density"
          value={preferences.density}
          options={[
            ["comfortable", "Comfortable"],
            ["compact", "Compact"],
          ]}
          onChange={(density) => update({ density })}
        />
      </div>
      <div className="setrow">
        <div className="tx">
          <b>Collapse sidebar by default</b>
          <span>Show icons only on desktop</span>
        </div>
        <Switch label={<span className="sr">Collapse sidebar by default</span>} checked={preferences.sidebarCollapsed} onChange={(sidebarCollapsed) => update({ sidebarCollapsed })} />
      </div>
      <div className="setrow">
        <div className="tx">
          <b>Reduce motion</b>
          <span>Follows your system setting automatically</span>
        </div>
        <Switch label={<span className="sr">Reduce motion</span>} checked={false} disabled />
      </div>
    </Card>
  );
}

/** Delete workspace (Phase 11): only for whoever holds workspace.delete; the modal asks for the workspace name. */
function DangerZone() {
  const workspace = useWorkspace();
  const remove = useDeleteWorkspace();
  const navigate = useNavigate();
  const [open, setOpen] = useState(false);
  const fieldError = remove.error instanceof ApiError ? remove.error.errors?.confirmName?.[0] ?? remove.error.title : remove.error?.message;
  return (
    <Card style={{ borderColor: "color-mix(in srgb,var(--err) 35%,var(--line))" }}>
      <CardHeader title="Danger zone" />
      <div className="setrow">
        <div className="tx">
          <b>Delete workspace</b>
          <span>Removes all schedules, sessions and settings. Twitch and Discord data stay on those platforms.</span>
        </div>
        <Button variant="danger" icon="trash" disabled={!workspace.data} onClick={() => setOpen(true)}>
          Delete
        </Button>
      </div>
      {open && workspace.data && (
        <DeleteWorkspaceModal
          name={workspace.data.name}
          busy={remove.isPending}
          error={fieldError}
          onClose={() => setOpen(false)}
          onConfirm={(typed) => remove.mutate(typed, { onSuccess: () => navigate("/sign-in", { replace: true }) })}
        />
      )}
    </Card>
  );
}

function AccountTab() {
  const { data: session } = useSession();
  const team = useTeam();
  return (
    <>
      <Card>
        <CardHeader title="Account" />
        {/* D2c: one shared account that signs in with Twitch, so no email, password or 2FA of our own. */}
        <div className="setrow">
          <div className="tx">
            <b>Sign-in</b>
            <span>Signed in with Twitch as {session?.user.twitchLogin ?? "troublecouple"}. Password and two-factor authentication are managed on Twitch.</span>
          </div>
          <Badge status="connected">Twitch</Badge>
        </div>
      </Card>
      <Card>
        <CardHeader title="Team" subtitle="People who can manage TroubleCouple Hub" />
        {team.data ? (
          team.data.map((m) => (
            <div className="li" key={m.id}>
              <Avatar name={m.displayName} />
              <div className="tx">
                <b>{m.displayName}</b>
                <span>{m.access}</span>
              </div>
              {m.teamRole === "moderator" ? <Badge role="mod">{TEAM_ROLE_LABEL[m.teamRole]}</Badge> : <Badge tone="acc">{TEAM_ROLE_LABEL[m.teamRole]}</Badge>}
            </div>
          ))
        ) : (
          <Loading error={team.error} onRetry={() => void team.refetch()} />
        )}
      </Card>
      {session?.permissions.includes("workspace.delete") && <DangerZone />}
    </>
  );
}
