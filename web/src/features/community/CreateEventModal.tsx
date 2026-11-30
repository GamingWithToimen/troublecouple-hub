import { useState } from "react";
import { Button } from "../../components/ui/Button";
import { Modal } from "../../components/ui/Modal";
import { Select, TextField } from "../../components/ui/TextField";
import { useToast } from "../../components/ui/Toast";
import { ApiError } from "../../lib/api/client";
import { fd, ft, isoD } from "../streams/format";
import { useCreateEvent, type CommunityEventType } from "./api";
import { EVENT_TYPE_LABELS } from "./EventsCard";

const TYPES = Object.entries(EVENT_TYPE_LABELS) as [CommunityEventType, string][];

/** "HH:mm" of an instant in Amsterdam, the form's zone. */
const amsterdamTime = (d: Date) => new Intl.DateTimeFormat("en-GB", { timeZone: "Europe/Amsterdam", hour: "2-digit", minute: "2-digit", hourCycle: "h23" }).format(d);

/** The prototype newevent modal: a community event, and a Discord scheduled event when its type is Discord event. */
export function CreateEventModal({ onClose }: { onClose: () => void }) {
  const [now] = useState(() => new Date());
  const [form, setForm] = useState({ name: "", type: "discord_event" as CommunityEventType, date: isoD(new Date(now.getTime() + 2 * 864e5)), time: "20:00" });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const create = useCreateEvent();
  const toast = useToast();
  const set = (change: Partial<typeof form>) => setForm((f) => ({ ...f, ...change }));

  const submit = () => {
    const problems: Record<string, string> = {};
    if (!form.name.trim()) problems.name = "Name the event";
    else if (form.name.trim().length > 80) problems.name = "Keep the name under 80 characters";
    if (!form.date) problems.date = "Pick a date";
    if (!form.time) problems.time = "Pick a time";
    else if (form.date && `${form.date}T${form.time}` <= `${isoD(now)}T${amsterdamTime(now)}`) problems.time = "Pick a time in the future";
    setErrors(problems);
    if (Object.keys(problems).length) return;
    create.mutate(
      { ...form, name: form.name.trim() },
      {
        onSuccess: (e) => {
          const at = new Date(e.startsAt);
          toast({ kind: "ok", title: "Event created", body: `${e.name} · ${fd(at)} at ${ft(at)}` });
          onClose();
        },
        onError: (e) => {
          if (e instanceof ApiError && e.errors) setErrors(Object.fromEntries(Object.entries(e.errors).map(([k, v]) => [k, v[0] ?? ""])));
          else setErrors({ name: e instanceof ApiError ? (e.detail ?? e.title) : "Something went wrong. Try again." });
        },
      },
    );
  };

  return (
    <Modal
      title="Create community event"
      description="Shows on the Community page and as a Discord scheduled event."
      width="narrow"
      onClose={onClose}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          <Button variant="primary" loading={create.isPending} onClick={submit}>
            Create event
          </Button>
        </>
      }
    >
      <form
        className="frm"
        noValidate
        onSubmit={(e) => {
          e.preventDefault();
          submit();
        }}
      >
        <TextField label="Event name" placeholder="e.g. Discord movie night" value={form.name} error={errors.name} onChange={(e) => set({ name: e.target.value })} />
        <div className="three">
          <Select label="Type" value={form.type} options={TYPES} error={errors.type} onChange={(e) => set({ type: e.target.value as CommunityEventType })} />
          <TextField label="Date" type="date" value={form.date} error={errors.date} onChange={(e) => set({ date: e.target.value })} />
          <TextField label="Time" type="time" value={form.time} error={errors.time} onChange={(e) => set({ time: e.target.value })} />
        </div>
      </form>
    </Modal>
  );
}
