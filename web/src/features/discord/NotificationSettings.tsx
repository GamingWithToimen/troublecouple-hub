import { useEffect, useRef, useState } from "react";
import { Button } from "../../components/ui/Button";
import { Card, CardHeader } from "../../components/ui/Card";
import { Skeleton } from "../../components/ui/Skeleton";
import { useToast } from "../../components/ui/Toast";
import { cx } from "../../components/ui/cx";
import { Icon } from "../../components/ui/Icon";
import { useUpcoming } from "../streams/api";
import { ft } from "../streams/format";
import { useDiscordNotifications, useSaveNotifications, useSendTest, type DiscordNotifications, type DiscordNotificationsInput } from "./api";
import { DiscordMessagePreview } from "./DiscordMessagePreview";
import { VARIABLES, insertAtCaret, templateError } from "./template";

const SWITCHES: [keyof Pick<DiscordNotifications, "onGoLive" | "onScheduleChange" | "onClipViews" | "onRaid">, string][] = [
  ["onGoLive", "When I go live"],
  ["onScheduleChange", "When the schedule changes"],
  ["onClipViews", "When a clip gets 1,000 views"],
  ["onRaid", "When we raid another channel"],
];

const SAVE_DELAY = 600;

/** The other channels TC Bot posts in (review I7); defaults come from the channel names when connecting. */
const MORE_CHANNELS: [keyof Pick<DiscordNotifications, "scheduleChannelId" | "clipChannelId" | "welcomeChannelId" | "logChannelId">, string][] = [
  ["scheduleChannelId", "Schedule post"],
  ["clipChannelId", "Clip feed"],
  ["welcomeChannelId", "Welcome messages"],
  ["logChannelId", "Bot log and tests"],
];

/** Prototype "Stream notifications": switches, channel, mention, the message with variables and a live preview. */
export function NotificationSettings() {
  const { data } = useDiscordNotifications(true);
  if (!data) {
    return (
      <Card>
        <Skeleton style={{ height: 260 }} />
      </Card>
    );
  }
  return <NotificationForm saved={data} />;
}

function NotificationForm({ saved }: { saved: DiscordNotifications }) {
  const toast = useToast();
  const save = useSaveNotifications();
  const test = useSendTest();
  const next = useUpcoming().data?.find((s) => s.status === "scheduled");
  const [form, setForm] = useState<DiscordNotificationsInput>(() => ({
    onGoLive: saved.onGoLive,
    onScheduleChange: saved.onScheduleChange,
    onClipViews: saved.onClipViews,
    onRaid: saved.onRaid,
    goLiveChannelId: saved.goLiveChannelId,
    mention: saved.mention,
    template: saved.template,
    welcomeTemplate: saved.welcomeTemplate,
    scheduleChannelId: saved.scheduleChannelId,
    clipChannelId: saved.clipChannelId,
    welcomeChannelId: saved.welcomeChannelId,
    logChannelId: saved.logChannelId,
  }));
  const [typed, setTyped] = useState(false);
  const area = useRef<HTMLTextAreaElement>(null);
  const error = templateError(form.template);
  const welcomeError = templateError(form.welcomeTemplate, ["member"]);
  const valid = (f: DiscordNotificationsInput) => templateError(f.template) === null && templateError(f.welcomeTemplate, ["member"]) === null;

  const persist = (next: DiscordNotificationsInput) =>
    save.mutate(next, { onError: (e) => toast({ kind: "err", title: "Could not save the notifications", body: e.message }) });

  const change = (patch: Partial<DiscordNotificationsInput>) => {
    const next = { ...form, ...patch };
    setForm(next);
    if (valid(next)) persist(next);
  };

  // The messages save 600 ms after the last keystroke, and only when both are valid.
  useEffect(() => {
    if (!typed || error || welcomeError) return;
    const timer = setTimeout(() => {
      setTyped(false);
      persist(form);
    }, SAVE_DELAY);
    return () => clearTimeout(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps -- saves the latest form when typing stops
  }, [form.template, form.welcomeTemplate, typed, error, welcomeError]);

  const insert = (name: string) => {
    const el = area.current;
    const start = el?.selectionStart ?? form.template.length;
    const end = el?.selectionEnd ?? form.template.length;
    const { value, caret } = insertAtCaret(form.template, start, end, `{${name}}`);
    setForm({ ...form, template: value });
    setTyped(true);
    requestAnimationFrame(() => {
      el?.focus();
      el?.setSelectionRange(caret, caret);
    });
  };

  const channel = saved.channels.find((c) => c.id === form.goLiveChannelId)?.name ?? "announcements";
  const role =
    form.mention === "everyone" ? "@everyone" : form.mention.startsWith("role:") ? `@${saved.roles.find((r) => `role:${r.id}` === form.mention)?.name ?? "role"}` : "";

  const sendTest = () =>
    test.mutate(form.template, {
      onSuccess: (r) => toast({ kind: "ok", title: "Test message sent", body: `Check ${r.channel} in your Discord server.` }),
      onError: (e) => toast({ kind: "err", title: "Could not send the test", body: e.message }),
    });

  return (
    <Card>
      <CardHeader
        title="Stream notifications"
        subtitle="What TC Bot posts when you go live or change the schedule"
        action={
          <Button size="sm" icon="zap" onClick={sendTest} loading={test.isPending} disabled={error !== null}>
            Send test
          </Button>
        }
      />
      <div className="g c2" style={{ gap: 24 }}>
        <div className="frm">
          {SWITCHES.map(([key, label]) => (
            <label key={key} className="sw">
              <input type="checkbox" role="switch" checked={form[key]} onChange={(e) => change({ [key]: e.target.checked })} />
              <span className="tr" />
              {label}
            </label>
          ))}
          <div className="two">
            <div className={cx("fld", !form.goLiveChannelId && "bad")}>
              <label htmlFor="nch">Channel</label>
              <select id="nch" className="sel" value={form.goLiveChannelId ?? ""} onChange={(e) => change({ goLiveChannelId: e.target.value || null })}>
                {!form.goLiveChannelId && <option value="">Pick a channel</option>}
                {saved.channels.map((c) => (
                  <option key={c.id} value={c.id}>
                    #{c.name}
                  </option>
                ))}
              </select>
              <span className="msg">
                <Icon name="alert" size="sm" />
                Pick a channel
              </span>
            </div>
            <div className="fld">
              <label htmlFor="nrole">Mention</label>
              <select id="nrole" className="sel" value={form.mention} onChange={(e) => change({ mention: e.target.value })}>
                {saved.roles.map((r) => (
                  <option key={r.id} value={`role:${r.id}`}>
                    @{r.name}
                  </option>
                ))}
                <option value="everyone">@everyone</option>
                <option value="none">No mention</option>
              </select>
            </div>
          </div>
          <div className="two" data-added="more-channels">
            {MORE_CHANNELS.map(([key, label]) => (
              <div key={key} className="fld">
                <label htmlFor={`nch-${key}`}>{label}</label>
                <select id={`nch-${key}`} className="sel" value={form[key] ?? ""} onChange={(e) => change({ [key]: e.target.value || null })}>
                  <option value="">Not posted</option>
                  {saved.channels.map((c) => (
                    <option key={c.id} value={c.id}>
                      #{c.name}
                    </option>
                  ))}
                </select>
              </div>
            ))}
          </div>
          <div className={cx("fld", error && "bad")}>
            <label htmlFor="ntm">Message</label>
            <textarea
              ref={area}
              id="ntm"
              className="in"
              rows={3}
              value={form.template}
              aria-invalid={error !== null}
              onChange={(e) => {
                setForm({ ...form, template: e.target.value });
                setTyped(true);
              }}
            />
            <span className="msg">
              <Icon name="alert" size="sm" />
              {error}
            </span>
            <div className="tags">
              {VARIABLES.map((v) => (
                <button key={v} type="button" className="tag" onClick={() => insert(v)}>
                  {`{${v}}`}
                </button>
              ))}
            </div>
          </div>
          {/* Decision D13: the welcome text is editable like the go-live one; {member} mentions the new member. */}
          <div className={cx("fld", welcomeError && "bad")} data-added="welcome-template">
            <label htmlFor="nwm">Welcome message</label>
            <textarea
              id="nwm"
              className="in"
              rows={2}
              value={form.welcomeTemplate}
              aria-invalid={welcomeError !== null}
              onChange={(e) => {
                setForm({ ...form, welcomeTemplate: e.target.value });
                setTyped(true);
              }}
            />
            <span className="msg">
              <Icon name="alert" size="sm" />
              {welcomeError}
            </span>
          </div>
        </div>
        <DiscordMessagePreview
          template={form.template}
          title={next?.title ?? "Test stream"}
          game={next?.category?.name ?? "Just Chatting"}
          time={next ? ft(new Date(next.startsAt)) : "20:00"}
          role={role}
          channel={channel}
        />
      </div>
    </Card>
  );
}
