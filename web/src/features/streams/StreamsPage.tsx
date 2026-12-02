import { useCallback, useState } from "react";
import { useSearchParams } from "react-router";
import { Alert } from "../../components/ui/Alert";
import { Button } from "../../components/ui/Button";
import { Card } from "../../components/ui/Card";
import { Icon } from "../../components/ui/Icon";
import { useToast } from "../../components/ui/Toast";
import { ApiError } from "../../lib/api/client";
import { categoryName, useCalendar, useCancelStream, useImportFromTwitch, useImportCsv, useDeleteStream, usePast, usePublish, useRestoreStream, useRetrySync, useStream, useUpcoming, type Stream } from "./api";
import { Calendar } from "./Calendar";
import { fd, ft, isoD, monthGrid, zoned } from "./format";
import { ClipFromVodModal } from "./ClipFromVodModal";
import { StreamDetail } from "./StreamDetail";
import { StreamFormModal, type StreamFormMode } from "./StreamFormModal";
import { PastTable, UpcomingTable } from "./StreamTables";
import { TwitchBanner } from "./TwitchBanner";

const nextDay = (iso: string) => new Date(Date.parse(`${iso}T00:00:00Z`) + 864e5).toISOString().slice(0, 10);

/**
 * Stream Management (prototype P.streams). The URL keeps the view (?view=list), month (?month=2026-12) and the
 * selected stream (?stream=id), so the page can be linked; ?new=1 and ?edit=1 open the form (Overview, Create menu).
 */
export function StreamsPage() {
  const [params, setParams] = useSearchParams();
  const toast = useToast();
  const [now] = useState(() => new Date());
  const today = isoD(now);
  const view = params.get("view") === "list" ? "list" : "cal";
  const selectedId = params.get("stream");
  // A link names only the stream: without a month the page opens on that stream's own month.
  const linked = useStream(params.get("month") === null ? selectedId : null);
  const [year, month] = (params.get("month") ?? (linked.data?.date ?? today).slice(0, 7)).split("-").map(Number) as [number, number];
  const grid = monthGrid(year, month - 1);

  const calendar = useCalendar(grid[0] ?? today, nextDay(grid.at(-1) ?? today));
  const upcoming = useUpcoming();
  const past = usePast(view === "list");
  const publish = usePublish();
  const remove = useDeleteStream();
  const restore = useRestoreStream();
  const cancel = useCancelStream();
  const retry = useRetrySync();
  const importer = useImportFromTwitch();
  const csvImporter = useImportCsv();

  const onImport = () =>
    importer.mutate(undefined, {
      onSuccess: (r) =>
        r.added + r.completed > 0
          ? toast({
              kind: "ok",
              title: "Imported from Twitch",
              body: [r.added && `${r.added} past ${r.added === 1 ? "broadcast" : "broadcasts"} added`, r.completed && `${r.completed} planned ${r.completed === 1 ? "stream" : "streams"} completed`].filter(Boolean).join(" · "),
            })
          : toast({ kind: "info", title: "Nothing new on Twitch", body: "Twitch keeps past broadcasts for 7 days. Use Import CSV for older streams." }),
      onError: (e) => toast({ kind: "err", title: "Could not import from Twitch", body: e.message }),
    });

  const onImportCsv = (file: File) =>
    csvImporter.mutate(file, {
      onSuccess: (r) => {
        const parts = [
          r.added && `${r.added} past ${r.added === 1 ? "stream" : "streams"} added`,
          r.updated && `${r.updated} ${r.updated === 1 ? "stream" : "streams"} got Twitch's numbers`,
          r.merged && `${r.merged} restarted ${r.merged === 1 ? "stream" : "streams"} joined`,
          r.kept && `${r.kept} measured by the hub kept`,
          r.skippedDays.length && `${r.skippedDays.length} ${r.skippedDays.length === 1 ? "day" : "days"} with different streams skipped`,
        ].filter(Boolean);
        toast(
          parts.length
            ? { kind: "ok", title: "CSV imported", body: parts.join(" · ") }
            : { kind: "info", title: "Nothing to import", body: "The file has no days with streamed minutes before today." },
        );
      },
      onError: (e) => toast({ kind: "err", title: "Could not import the CSV", body: e instanceof ApiError ? (e.errors?.file?.[0] ?? e.message) : e.message }),
    });

  const known = [...(calendar.data?.streams ?? []), ...(upcoming.data ?? []), ...(past.data?.items ?? []), ...(linked.data ? [linked.data] : [])];
  const selected = known.find((s) => s.id === selectedId) ?? (selectedId ? undefined : (upcoming.data?.[0] ?? calendar.data?.streams[0]));

  const [mode, setMode] = useState<StreamFormMode | null>(null);
  const [clipping, setClipping] = useState<Stream | null>(null);
  const urlMode: StreamFormMode | null = params.get("new") === "1" ? { kind: "new" } : params.get("edit") === "1" && selected ? { kind: "edit", stream: selected } : null;
  const formMode = mode ?? urlMode;

  const update = useCallback(
    (changes: Record<string, string | null>) =>
      setParams(
        (p) => {
          const next = new URLSearchParams(p);
          for (const [k, v] of Object.entries(changes)) {
            if (v === null) next.delete(k);
            else next.set(k, v);
          }
          return next;
        },
        { replace: true },
      ),
    [setParams],
  );

  // One URL update per action: two in a row would each start from the old URL and undo the other.
  const select = (s: Stream, also: Record<string, string | null> = {}) => {
    const z = zoned(new Date(s.startsAt));
    update({ stream: s.id, month: `${z.year}-${String(z.month + 1).padStart(2, "0")}`, view: null, ...also });
  };

  const closeForm = useCallback(() => {
    setMode(null);
    update({ new: null, edit: null });
  }, [update]);

  const onSaved = (s: Stream, created: boolean) => {
    setMode(null);
    select(s, { new: null, edit: null });
    const d = new Date(s.startsAt);
    toast({
      kind: "ok",
      title: !created ? "Stream updated" : s.status === "draft" ? "Draft saved" : "Stream scheduled",
      body: `${fd(d)} at ${ft(d)} · ${categoryName(s)}${s.status === "ended" ? "" : s.status === "draft" ? " · not visible on Twitch yet" : " · syncing to Twitch"}`,
    });
  };

  const onDelete = (s: Stream) => {
    setMode(null);
    update({ stream: null, new: null, edit: null });
    remove.mutate(s.id, {
      onSuccess: () =>
        toast({
          kind: "info",
          title: "Stream deleted",
          body: s.title,
          undo: () => restore.mutate(s.id, { onSuccess: (r) => select(r) }),
        }),
      onError: (e) => toast({ kind: "err", title: "Could not delete the stream", body: e.message }),
    });
  };

  const onCancelStream = (s: Stream) => {
    closeForm();
    cancel.mutate(
      { id: s.id },
      {
        onSuccess: () => toast({ kind: "ok", title: "Stream cancelled", body: s.syncStatus === "not_synced" ? s.title : `${s.title} is marked as cancelled on Twitch.` }),
        onError: (e) => toast({ kind: "err", title: "Could not cancel the stream", body: e.message }),
      },
    );
  };

  const onPublish = (s: Stream) =>
    publish.mutate(s.id, {
      onSuccess: () => toast({ kind: "ok", title: "Stream published", body: `${s.title} is now on your Twitch schedule.` }),
      onError: (e) => toast({ kind: "err", title: "Could not publish", body: e.message }),
    });

  const onPlanDay = (day: string) => {
    const onDay = known.filter((s) => isoD(new Date(s.startsAt)) === day);
    if (onDay[0] && window.matchMedia?.("(max-width: 680px)").matches) {
      select(onDay[0]);
      return;
    }
    if (day < today) {
      toast({ kind: "info", title: "That day has passed", body: "Pick today or a later date to plan a stream." });
      return;
    }
    setMode({ kind: "new", date: day });
  };

  const navigate = (delta: -1 | 0 | 1) => {
    if (delta === 0) {
      update({ month: null });
      return;
    }
    const d = new Date(Date.UTC(year, month - 1 + delta, 1));
    update({ month: `${d.getUTCFullYear()}-${String(d.getUTCMonth() + 1).padStart(2, "0")}` });
  };

  const loadError = calendar.error ?? upcoming.error;

  return (
    <>
      <div className="ph">
        <div className="tx">
          <p>
            Plan, edit and publish your Twitch schedule. Changes sync to Twitch and to <b>#stream-schedule</b> on Discord.
          </p>
        </div>
        <div className="acts">
          <div className="seg" role="group" aria-label="View">
            {(
              [
                ["cal", "Calendar", "cal"],
                ["list", "List", "list"],
              ] as const
            ).map(([v, label, icon]) => (
              <button key={v} type="button" className={view === v ? "on" : undefined} aria-pressed={view === v} onClick={() => update({ view: v === "list" ? "list" : null })}>
                <Icon name={icon} size="sm" />
                {label}
              </button>
            ))}
          </div>
          <Button variant="primary" icon="plus" onClick={() => setMode({ kind: "new" })}>
            Create stream
          </Button>
        </div>
      </div>

      <TwitchBanner />

      {loadError && (
        <Alert tone="error" title="Could not load your streams" action={<Button size="sm" onClick={() => void Promise.all([calendar.refetch(), upcoming.refetch()])}>Try again</Button>}>
          {loadError.message}
        </Alert>
      )}

      {view === "cal" && (
        <div className="g c84" style={{ alignItems: "start" }}>
          <Card>
            <Calendar
              year={year}
              month={month - 1}
              today={today}
              streams={calendar.data?.streams}
              sessions={calendar.data?.sessions}
              selectedId={selected?.id}
              onSelect={select}
              onPlanDay={onPlanDay}
              onNavigate={navigate}
            />
          </Card>
          <section className="card detail" aria-live="polite">
            <StreamDetail
              stream={selected}
              busy={publish.isPending || retry.isPending}
              onEdit={(s) => setMode({ kind: "edit", stream: s })}
              onDuplicate={(s) => setMode({ kind: "copy", stream: s })}
              onClipFromVod={setClipping}
              onPublish={onPublish}
              onRetrySync={(s) => retry.mutate(s.id, { onError: (e) => toast({ kind: "err", title: "Retry failed", body: e.message }) })}
            />
          </section>
        </div>
      )}

      <UpcomingTable streams={upcoming.data} onSelect={select} onEdit={(s) => setMode({ kind: "edit", stream: s })} />

      {view === "list" && <PastTable streams={past.data?.items} onSelect={select} onImport={onImport} importing={importer.isPending} onImportCsv={onImportCsv} importingCsv={csvImporter.isPending} />}

      {clipping && <ClipFromVodModal stream={clipping} onClose={() => setClipping(null)} />}
      {formMode && (
        <StreamFormModal
          key={formMode.kind === "new" ? `new-${formMode.date ?? ""}` : `${formMode.kind}-${formMode.stream.id}`}
          mode={formMode}
          now={now}
          onClose={closeForm}
          onSaved={onSaved}
          onDelete={onDelete}
          onCancelStream={onCancelStream}
        />
      )}
    </>
  );
}
