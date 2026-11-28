import { useState, type FormEvent } from "react";
import { Alert } from "../../components/ui/Alert";
import { Button } from "../../components/ui/Button";
import { Icon } from "../../components/ui/Icon";
import { Modal } from "../../components/ui/Modal";
import { SegmentedControl } from "../../components/ui/SegmentedControl";
import { Switch } from "../../components/ui/Switch";
import { ApiError } from "../../lib/api/client";
import {
  useSaveStream,
  type Category,
  type Stream,
  type StreamInput,
} from "./api";
import { CategorySelect } from "./CategorySelect";
import { durf, fd, ft, isoD } from "./format";
import { TagInput } from "./TagInput";

export type StreamFormMode =
  | { kind: "new"; date?: string }
  | { kind: "edit"; stream: Stream }
  | { kind: "copy"; stream: Stream };

const LENGTHS = [60, 90, 120, 150, 180, 210, 240, 300, 360, 720];
const DAY = 864e5;

/** Prototype streamForm(): a copy moves a week ahead, or to two days from now when that is already past. */
function initial(
  mode: StreamFormMode,
  now: Date,
): { input: StreamInput; category: Category | null } {
  if (mode.kind === "new") {
    return {
      input: {
        title: "",
        categoryId: null,
        date: mode.date ?? isoD(new Date(now.getTime() + 2 * DAY)),
        time: "20:00",
        durationMin: 180,
        status: "scheduled",
        description: "",
        tags: ["English"],
        postDiscordAlert: true,
      },
      category: null,
    };
  }

  const s = mode.stream;
  let date = s.date;
  if (mode.kind === "copy") {
    const next = new Date(new Date(s.startsAt).getTime() + 7 * DAY);
    date = isoD(next < now ? new Date(now.getTime() + 2 * DAY) : next);
  }

  return {
    input: {
      title: s.title,
      categoryId: s.category?.id ?? null,
      date,
      time: s.time,
      durationMin: s.durationMin,
      status:
        mode.kind === "copy" || s.status !== "draft" ? "scheduled" : "draft",
      description: s.description,
      tags: s.tags,
      postDiscordAlert: s.postDiscordAlert,
    },
    category: s.category,
  };
}

/** Field errors from the API, with startsAt shown under the date (prototype f-sd). */
const fieldErrors = (error: unknown): Record<string, string> => {
  if (!(error instanceof ApiError) || !error.errors) return {};
  const out: Record<string, string> = {};
  for (const [k, v] of Object.entries(error.errors))
    if (v[0]) out[k === "startsAt" ? "date" : k] = v[0];
  return out;
};

interface StreamFormModalProps {
  mode: StreamFormMode;
  now: Date;
  onClose: () => void;
  onSaved: (stream: Stream, created: boolean) => void;
  onDelete: (stream: Stream) => void;
  onCancelStream: (stream: Stream) => void;
}

export function StreamFormModal({
  mode,
  now,
  onClose,
  onSaved,
  onDelete,
  onCancelStream,
}: StreamFormModalProps) {
  const start = initial(mode, now);
  const [form, setForm] = useState(start.input);
  const [category, setCategory] = useState(start.category);
  const [local, setLocal] = useState<Record<string, string>>({});
  const [confirmDelete, setConfirmDelete] = useState(false);
  const save = useSaveStream();
  const editing = mode.kind === "edit" ? mode.stream : undefined;
  // A stream that already happened on Twitch: only its record (game, title, notes) can be fixed.
  const past = editing?.status === "ended";
  const errors = { ...fieldErrors(save.error), ...local };
  const stale = save.error instanceof ApiError && save.error.status === 412;
  const other =
    save.error instanceof ApiError && !save.error.errors && !stale
      ? save.error
      : null;
  const set = <K extends keyof StreamInput>(key: K, value: StreamInput[K]) => {
    setForm((f) => ({ ...f, [key]: value }));
    setLocal((l) =>
      Object.fromEntries(
        Object.entries(l).filter(
          ([k]) => k !== (key === "time" ? "date" : key),
        ),
      ),
    );
  };

  const submit = (e?: FormEvent) => {
    e?.preventDefault();
    const problems: Record<string, string> = {};
    if (!form.title.trim())
      problems.title = "Give the stream a title so viewers know what to expect";
    if (!form.categoryId && !past) problems.categoryId = "Choose a category";
    // Same rule as the server, checked in Amsterdam time (the form's zone).
    if (
      !past &&
      `${form.date}T${form.time}` <=
        `${isoD(now)}T${new Intl.DateTimeFormat("en-GB", { timeZone: "Europe/Amsterdam", hour: "2-digit", minute: "2-digit", hourCycle: "h23" }).format(now)}`
    ) {
      problems.date = "Pick a time in the future";
    }
    setLocal(problems);
    if (Object.keys(problems).length) {
      document
        .getElementById(
          problems.title ? "sf-title" : problems.date ? "sf-date" : "sf-title",
        )
        ?.focus();
      return;
    }
    save.mutate(
      { input: { ...form, title: form.title.trim() }, existing: editing },
      { onSuccess: (s) => onSaved(s, !editing) },
    );
  };

  return (
    <Modal
      title={
        past
          ? "Edit past stream"
          : editing
            ? "Edit stream"
            : "Schedule a stream"
      }
      description={
        past
          ? "Fix the game, title and notes of this broadcast. Its date and length come from Twitch."
          : editing
            ? "Changes sync to Twitch and update the Discord schedule post."
            : "Adds the stream to your Twitch schedule and the Clubhouse calendar."
      }
      onClose={onClose}
      footer={
        <>
          {editing && (
            <>
              <Button
                variant="danger"
                icon="trash"
                className="left"
                onClick={() => {
                  if (confirmDelete) onDelete(editing);
                  else setConfirmDelete(true);
                }}
              >
                {confirmDelete ? "Click again to delete" : "Delete"}
              </Button>
              {!past && (
                <Button variant="ghost" onClick={() => onCancelStream(editing)}>
                  Cancel stream
                </Button>
              )}
            </>
          )}
          <Button variant="ghost" onClick={onClose}>
            {editing ? "Close" : "Cancel"}
          </Button>
          <Button
            variant="primary"
            onClick={() => submit()}
            loading={save.isPending}
          >
            {editing ? "Save changes" : "Schedule stream"}
          </Button>
        </>
      }
    >
      <form className="frm" id="sf" noValidate onSubmit={submit}>
        {stale && (
          <Alert
            tone="warning"
            title="This stream changed in another tab. Reload to see the latest version"
          >
            Close this form and open the stream again to see the newest details.
          </Alert>
        )}
        {other && (
          <Alert tone="error" title={other.title}>
            {other.detail ??
              "Your changes are kept in the form. Try again in a moment."}
          </Alert>
        )}
        <div className={errors.title ? "fld bad" : "fld"}>
          <label htmlFor="sf-title">Stream title</label>
          <input
            className="in"
            id="sf-title"
            maxLength={140}
            value={form.title}
            aria-invalid={Boolean(errors.title)}
            placeholder="e.g. Lethal Company with chat: quota or bust"
            onChange={(e) => set("title", e.target.value)}
          />
          <span className="hint">
            <span>{form.title.length}</span>/140 · shown on Twitch and in the
            go-live alert
          </span>
          <span className="msg">
            <Icon name="alert" size="sm" />
            {errors.title}
          </span>
        </div>
        <div className="two">
          <CategorySelect
            value={category}
            error={errors.categoryId}
            onChange={(c) => {
              setCategory(c);
              set("categoryId", c.id);
            }}
          />
          {past ? (
            <div className="fld">
              <span className="lbl">Broadcast</span>
              <span style={{ lineHeight: "42px" }}>
                {fd(new Date(editing.startsAt))} ·{" "}
                {ft(new Date(editing.startsAt))} · {durf(editing.durationMin)}
              </span>
            </div>
          ) : (
            <div className="fld">
              <span className="lbl">Status</span>
              <SegmentedControl<"scheduled" | "draft">
                label="Status"
                value={form.status}
                options={[
                  ["scheduled", "Scheduled"],
                  ["draft", "Draft"],
                ]}
                onChange={(v) => set("status", v)}
              />
            </div>
          )}
        </div>
        {!past && (
          <div className="three">
            <div className={errors.date ? "fld bad" : "fld"}>
              <label htmlFor="sf-date">Date</label>
              <input
                className="in"
                id="sf-date"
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
              <label htmlFor="sf-time">Planned start</label>
              <input
                className="in"
                id="sf-time"
                type="time"
                value={form.time}
                onChange={(e) => set("time", e.target.value)}
              />
              <span className="msg">
                <Icon name="alert" size="sm" />
                {errors.time}
              </span>
            </div>
            <div className="fld">
              <label htmlFor="sf-length">Length</label>
              <select
                className="sel"
                id="sf-length"
                value={form.durationMin}
                onChange={(e) => set("durationMin", Number(e.target.value))}
              >
                {LENGTHS.map((m) => (
                  <option key={m} value={m}>
                    {durf(m)}
                  </option>
                ))}
              </select>
            </div>
          </div>
        )}
        <div className={errors.description ? "fld bad" : "fld"}>
          <label htmlFor="sf-desc">Description</label>
          <textarea
            className="in"
            id="sf-desc"
            rows={3}
            maxLength={300}
            placeholder="What is the plan? Any giveaways or viewer games?"
            value={form.description}
            onChange={(e) => set("description", e.target.value)}
          />
          <span className="msg">
            <Icon name="alert" size="sm" />
            {errors.description}
          </span>
        </div>
        <TagInput
          id="sf-tags"
          tags={form.tags}
          onChange={(tags) => set("tags", tags)}
        />
        {errors.tags && (
          <span
            className="msg"
            style={{ display: "flex", color: "var(--err)" }}
          >
            <Icon name="alert" size="sm" />
            {errors.tags}
          </span>
        )}
        {!past && (
          <Switch
            label="Post a go-live alert in #announcements"
            checked={form.postDiscordAlert}
            onChange={(v) => set("postDiscordAlert", v)}
          />
        )}
      </form>
    </Modal>
  );
}
