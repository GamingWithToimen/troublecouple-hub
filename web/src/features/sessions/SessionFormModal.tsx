import { useState, type FormEvent } from "react";
import { Alert } from "../../components/ui/Alert";
import { Button } from "../../components/ui/Button";
import { Icon } from "../../components/ui/Icon";
import { Modal } from "../../components/ui/Modal";
import { Stepper } from "../../components/ui/Stepper";
import { Switch } from "../../components/ui/Switch";
import { ApiError } from "../../lib/api/client";
import { useDiscordChannels, useDiscordConnected, useDiscordNotifications } from "../discord/api";
import type { Category } from "../streams/api";
import { CategorySelect } from "../streams/CategorySelect";
import { ft, isoD } from "../streams/format";
import { useCancelSession, useSaveSession, type Audience, type Platform, type SessionDetail, type SessionInput } from "./api";
import { AUDIENCE_LABELS, PLATFORM_LABELS } from "./format";

const DAY = 864e5;

/** The workspace clock (Amsterdam) as "HH:mm", to compare with the form's date and time. */
const nowTime = (now: Date) =>
  new Intl.DateTimeFormat("en-GB", { timeZone: "Europe/Amsterdam", hour: "2-digit", minute: "2-digit", hourCycle: "h23" }).format(now);

function initial(existing: SessionDetail | undefined, now: Date): { input: SessionInput; category: Category | null } {
  if (!existing) {
    return {
      input: {
        categoryId: null,
        title: "",
        date: isoD(new Date(now.getTime() + 2 * DAY)),
        time: "21:00",
        platform: "pc",
        maxPlayers: 4,
        voiceChannelId: null,
        audience: "everyone",
        notes: "",
        addMe: true,
      },
      category: null,
    };
  }

  const at = new Date(existing.startsAt);
  return {
    input: {
      categoryId: existing.game.id,
      title: existing.title,
      date: isoD(at),
      time: ft(at),
      platform: existing.platform,
      maxPlayers: existing.maxPlayers,
      voiceChannelId: existing.voice?.id ?? null,
      audience: existing.audience,
      notes: existing.notes ?? "",
    },
    category: { id: existing.game.id, twitchId: "", name: existing.game.name, boxArtUrl: existing.game.boxArtUrl },
  };
}

const fieldErrors = (error: unknown): Record<string, string> => {
  if (!(error instanceof ApiError) || !error.errors) return {};
  const out: Record<string, string> = {};
  // The domain names the start startsAt; the form shows it under the date.
  for (const [k, v] of Object.entries(error.errors)) if (v[0]) out[k === "startsAt" ? "date" : k] = v[0];
  return out;
};

interface SessionFormModalProps {
  existing?: SessionDetail;
  now: Date;
  onClose: () => void;
  onSaved: (session: SessionDetail, created: boolean, channel: string | null) => void;
  onCancelled: (session: SessionDetail) => void;
}

/** Prototype sessionForm: schedule a gaming session, or edit one (D12) with Cancel session in the footer. */
export function SessionFormModal({ existing, now, onClose, onSaved, onCancelled }: SessionFormModalProps) {
  const start = initial(existing, now);
  const [form, setForm] = useState(start.input);
  const [category, setCategory] = useState(start.category);
  const [local, setLocal] = useState<Record<string, string>>({});
  const [confirmCancel, setConfirmCancel] = useState(false);
  const save = useSaveSession();
  const cancel = useCancelSession();
  const discord = useDiscordConnected();
  const voiceGroups = useDiscordChannels(discord).data ?? [];
  const notifications = useDiscordNotifications(discord).data;
  const voices = voiceGroups.filter((g) => g.voice).flatMap((g) => g.channels);
  // null: Discord is not connected; "": connected, but the session channel is unknown.
  const channel = discord ? (notifications?.channels.find((c) => c.id === notifications.sessionChannelId)?.name ?? "") : null;
  const errors = { ...fieldErrors(save.error), ...local };
  const stale = save.error instanceof ApiError && save.error.status === 412;
  const other = save.error instanceof ApiError && !save.error.errors && !stale ? save.error : null;

  const set = <K extends keyof SessionInput>(key: K, value: SessionInput[K]) => {
    setForm((f) => ({ ...f, [key]: value }));
    setLocal((l) => Object.fromEntries(Object.entries(l).filter(([k]) => k !== (key === "time" ? "date" : key))));
  };

  const submit = (e?: FormEvent) => {
    e?.preventDefault();
    const problems: Record<string, string> = {};
    if (!form.title.trim()) problems.title = "Add a title for the session";
    if (!form.categoryId) problems.categoryId = "Choose a game";
    if (`${form.date}T${form.time}` <= `${isoD(now)}T${nowTime(now)}`) problems.date = "Pick a future date";
    setLocal(problems);
    if (Object.keys(problems).length) {
      document.getElementById(problems.title ? "gf-title" : problems.date ? "gf-date" : "gf-title")?.focus();
      return;
    }
    const input = { ...form, title: form.title.trim(), notes: form.notes.trim() };
    if (existing) delete input.addMe;
    save.mutate({ input, existing }, { onSuccess: (s) => onSaved(s, !existing, channel) });
  };

  return (
    <Modal
      title={existing ? "Edit session" : "Schedule a gaming session"}
      description={`Invite your community to play. The session is posted in ${channel ? `#${channel}` : "Discord"}.`}
      width="wide"
      onClose={onClose}
      footer={
        <>
          {existing && (
            <Button
              variant="danger"
              className="left"
              loading={cancel.isPending}
              onClick={() => {
                if (!confirmCancel) {
                  setConfirmCancel(true);
                  return;
                }
                cancel.mutate(existing.id, { onSuccess: () => onCancelled(existing) });
              }}
            >
              {confirmCancel ? "Click again to cancel" : "Cancel session"}
            </Button>
          )}
          <Button variant="ghost" onClick={onClose}>
            {existing ? "Close" : "Cancel"}
          </Button>
          <Button variant="primary" onClick={() => submit()} loading={save.isPending}>
            {existing ? "Save changes" : "Schedule session"}
          </Button>
        </>
      }
    >
      <form className="frm" id="gf" noValidate onSubmit={submit}>
        {stale && (
          <Alert tone="warning" title="This session changed in another tab. Reload to see the latest version">
            Close this form and open the session again to see the newest details.
          </Alert>
        )}
        {other && (
          <Alert tone="error" title={other.title}>
            {other.detail ?? "Your changes are kept in the form. Try again in a moment."}
          </Alert>
        )}
        {cancel.error instanceof ApiError && (
          <Alert tone="error" title={cancel.error.title}>
            {cancel.error.detail ?? "Try again in a moment."}
          </Alert>
        )}
        <CategorySelect
          value={category}
          error={errors.categoryId}
          onChange={(c) => {
            setCategory(c);
            set("categoryId", c.id);
          }}
        />
        <div className={errors.title ? "fld bad" : "fld"}>
          <label htmlFor="gf-title">Session title</label>
          <input
            className="in"
            id="gf-title"
            maxLength={80}
            value={form.title}
            aria-invalid={Boolean(errors.title)}
            placeholder="e.g. Viewer crew #13"
            onChange={(e) => set("title", e.target.value)}
          />
          <span className="msg">
            <Icon name="alert" size="sm" />
            {errors.title}
          </span>
        </div>
        <div className="three">
          <div className={errors.date ? "fld bad" : "fld"}>
            <label htmlFor="gf-date">Date</label>
            <input
              className="in"
              id="gf-date"
              type="date"
              min={isoD(now)}
              value={form.date}
              aria-invalid={Boolean(errors.date)}
              onChange={(e) => set("date", e.target.value)}
            />
            <span className="msg">
              <Icon name="alert" size="sm" />
              {errors.date}
            </span>
          </div>
          <div className={errors.time ? "fld bad" : "fld"}>
            <label htmlFor="gf-time">Start time</label>
            <input className="in" id="gf-time" type="time" value={form.time} onChange={(e) => set("time", e.target.value)} />
            <span className="msg">
              <Icon name="alert" size="sm" />
              {errors.time}
            </span>
          </div>
          <div className={errors.maxPlayers ? "bad" : undefined}>
            <Stepper label="Max players" value={form.maxPlayers} min={2} max={32} onChange={(v) => set("maxPlayers", v)} />
            {errors.maxPlayers && (
              <span className="msg" style={{ display: "flex", color: "var(--err)" }}>
                <Icon name="alert" size="sm" />
                {errors.maxPlayers}
              </span>
            )}
          </div>
        </div>
        <div className="three">
          <div className="fld">
            <label htmlFor="gf-platform">Platform</label>
            <select className="sel" id="gf-platform" value={form.platform} onChange={(e) => set("platform", e.target.value as Platform)}>
              {Object.entries(PLATFORM_LABELS).map(([v, l]) => (
                <option key={v} value={v}>
                  {l}
                </option>
              ))}
            </select>
          </div>
          <div className={errors.voiceChannelId ? "fld bad" : "fld"}>
            <label htmlFor="gf-voice">Voice channel</label>
            {discord ? (
              <select className="sel" id="gf-voice" value={form.voiceChannelId ?? ""} onChange={(e) => set("voiceChannelId", e.target.value || null)}>
                <option value="">No voice channel</option>
                {existing?.voice && !voices.some((v) => v.id === existing.voice?.id) && <option value={existing.voice.id}>{existing.voice.name}</option>}
                {voices.map((v) => (
                  <option key={v.id} value={v.id}>
                    {v.name}
                  </option>
                ))}
              </select>
            ) : (
              <select className="sel" id="gf-voice" disabled value="">
                <option value="">{existing?.voice ? existing.voice.name : "Connect Discord to pick a voice channel"}</option>
              </select>
            )}
            <span className="msg">
              <Icon name="alert" size="sm" />
              {errors.voiceChannelId}
            </span>
          </div>
          <div className="fld">
            <label htmlFor="gf-audience">Who can join</label>
            <select className="sel" id="gf-audience" value={form.audience} onChange={(e) => set("audience", e.target.value as Audience)}>
              {Object.entries(AUDIENCE_LABELS).map(([v, l]) => (
                <option key={v} value={v}>
                  {l}
                </option>
              ))}
            </select>
          </div>
        </div>
        <div className={errors.notes ? "fld bad" : "fld"}>
          <label htmlFor="gf-notes">Notes for players</label>
          <textarea
            className="in"
            id="gf-notes"
            rows={2}
            maxLength={500}
            placeholder="Rules, mods to install, what to bring"
            value={form.notes}
            onChange={(e) => set("notes", e.target.value)}
          />
          <span className="msg">
            <Icon name="alert" size="sm" />
            {errors.notes}
          </span>
        </div>
        {!existing && <Switch label="Add me as a player" checked={form.addMe ?? true} onChange={(v) => set("addMe", v)} />}
      </form>
    </Modal>
  );
}
