import { useQueryClient } from "@tanstack/react-query";
import { useRef, useState } from "react";
import { useSearchParams } from "react-router";
import { kf } from "../../components/data/LineChart";
import { Button } from "../../components/ui/Button";
import { Icon } from "../../components/ui/Icon";
import { SegmentedControl } from "../../components/ui/SegmentedControl";
import { Skeleton } from "../../components/ui/Skeleton";
import { useToast } from "../../components/ui/Toast";
import { ApiError } from "../../lib/api/client";
import { uploadFile } from "../../lib/api/upload";
import { TwitchBanner } from "../streams/TwitchBanner";
import { useWorkspace } from "../workspace/api";
import { CLIPS, useClips, useImportClips, useSyncClips, type Clip } from "./api";
import { ClipCard } from "./ClipCard";
import { ClipModal } from "./ClipModal";
import { DEFAULT_FILTERS, hasFilters, parseFilters, toParams, type ClipFilters, type ClipSort, type ClipType } from "./filters";

const STATUS_OPTIONS: [ClipFilters["status"], string][] = [
  ["all", "Any status"],
  ["published", "Published"],
  ["processing", "Processing"],
  ["draft", "Draft"],
  ["archived", "Archived"],
];

const SORT_OPTIONS: [ClipSort, string][] = [
  ["new", "Newest first"],
  ["views", "Most viewed"],
  ["fast", "Fastest start"],
];

/** Content & Clips (prototype P.clips). Every filter lives in the URL, so a link or a reload shows the same list. */
export function ClipsPage() {
  const [params, setParams] = useSearchParams();
  const filters = parseFilters(params);
  const clipId = params.get("clip");
  const list = useClips(filters);
  const sync = useSyncClips();
  const importer = useImportClips();
  const client = useQueryClient();
  const fileInput = useRef<HTMLInputElement>(null);
  const [uploading, setUploading] = useState<{ index: number; total: number; fraction: number } | null>(null);
  const toast = useToast();
  const channel = useWorkspace().data?.twitchChannelLogin ?? "troublecouple";

  const update = (change: Partial<ClipFilters>, keepPage = false) => {
    const next = toParams({ ...filters, ...change, page: keepPage ? (change.page ?? filters.page) : 1 });
    if (clipId) next.set("clip", clipId);
    setParams(next, { replace: true });
  };
  const openClip = (c: Clip) => {
    const next = new URLSearchParams(params);
    next.set("clip", c.id);
    setParams(next);
  };
  const closeClip = () => {
    const next = new URLSearchParams(params);
    next.delete("clip");
    setParams(next, { replace: true });
  };
  const clear = () => setParams(toParams({ ...DEFAULT_FILTERS, view: filters.view }), { replace: true });

  const onSync = () =>
    sync.mutate(undefined, {
      onSuccess: (r) =>
        toast(
          r.added > 0
            ? { kind: "ok", title: `${r.added} new ${r.added === 1 ? "clip" : "clips"} from Twitch`, body: "They are under Processing until you review them." }
            : { kind: "info", title: "No new clips", body: "Twitch has nothing new since the last sync." },
        ),
      onError: (e) => toast({ kind: "err", title: "Could not sync clips", body: e.message }),
    });

  const onImport = () =>
    importer.mutate(undefined, {
      onSuccess: (r) =>
        toast(
          r.added > 0
            ? { kind: "ok", title: `${r.added} ${r.added === 1 ? "clip" : "clips"} imported from Twitch`, body: "Older clips are marked Published; clips from the last two days wait for review." }
            : { kind: "info", title: "Nothing new to import", body: "Every clip Twitch has for the channel is already here." },
        ),
      onError: (e) => toast({ kind: "err", title: "Could not import clips", body: e.message }),
    });

  /** D31: one file at a time, so each gets its own progress and its own error. */
  const onUpload = async (files: File[]) => {
    let done = 0;
    for (const [index, file] of files.entries()) {
      setUploading({ index, total: files.length, fraction: 0 });
      const form = new FormData();
      form.append("file", file);
      try {
        await uploadFile<Clip>("/api/clips/upload", form, (fraction) => setUploading({ index, total: files.length, fraction }));
        done++;
      } catch (e) {
        const reason = e instanceof ApiError ? (e.errors?.file?.[0] ?? e.title) : e instanceof Error ? e.message : "";
        toast({ kind: "err", title: `Could not upload ${file.name}`, body: reason });
      }
    }
    setUploading(null);
    void client.invalidateQueries({ queryKey: CLIPS });
    if (done > 0) toast({ kind: "ok", title: `${done} ${done === 1 ? "clip" : "clips"} uploaded`, body: "They are Drafts until you publish them." });
  };

  const data = list.data;
  const facets = data?.facets;
  const active = hasFilters(filters);

  return (
    <>
      <div className="ph">
        <div className="tx">
          <p>
            {facets
              ? `${facets.all} clips and highlights with ${kf(facets.totalViews)} total views. Clips made by your community appear here within a few minutes.`
              : "Clips made by your community appear here within a few minutes."}
          </p>
        </div>
        <div className="acts">
          {/* Not in the prototype (D31): upload mp4 clips to the hub, up to 500 MB each. */}
          <Button variant="ghost" icon="plus" onClick={() => fileInput.current?.click()} loading={uploading !== null} data-added="upload-clips">
            {uploading ? `Uploading ${uploading.index + 1} of ${uploading.total} · ${Math.round(uploading.fraction * 100)}%` : "Upload mp4"}
          </Button>
          <input
            ref={fileInput}
            type="file"
            accept="video/mp4,.mp4"
            multiple
            hidden
            aria-label="mp4 files to upload"
            onChange={(e) => {
              const files = [...(e.target.files ?? [])];
              e.target.value = "";
              if (files.length) void onUpload(files);
            }}
          />
          {/* Not in the prototype: brings in the clips made before the hub (the sync only looks back 48 hours). */}
          <Button variant="ghost" icon="down" onClick={onImport} loading={importer.isPending} data-added="import-clips">
            Import all from Twitch
          </Button>
          <Button icon="refresh" onClick={onSync} loading={sync.isPending}>
            Sync from Twitch
          </Button>
          {/* Decision D4: Twitch has no API to export a highlight, so this opens Twitch's own tool. */}
          <a className="btn pri" href={`https://dashboard.twitch.tv/u/${channel}/content/video-producer`} target="_blank" rel="noreferrer">
            <Icon name="scissors" />
            New highlight
          </a>
        </div>
      </div>

      <TwitchBanner />

      <section className="card" style={{ padding: "14px 16px" }}>
        <div className="row" style={{ gap: 10 }}>
          <div className="withicon" style={{ flex: "1 1 240px" }}>
            <Icon name="search" />
            <input
              className="in"
              type="search"
              placeholder="Search titles, clippers or games"
              aria-label="Search clips"
              value={filters.q}
              onChange={(e) => update({ q: e.target.value })}
            />
          </div>
          <SegmentedControl<ClipType>
            label="Type"
            value={filters.type}
            onChange={(type) => update({ type })}
            options={[
              ["all", <>All<span className="dim">{facets?.all ?? ""}</span></>],
              ["clip", <>Clips<span className="dim">{facets?.clips ?? ""}</span></>],
              ["highlight", <>Highlights<span className="dim">{facets?.highlights ?? ""}</span></>],
              // D31: only once there are uploads, so the bar matches the prototype until then.
              ...((facets?.uploads ?? 0) > 0 || filters.type === "upload" ? [["upload", <>Uploads<span className="dim">{facets?.uploads ?? ""}</span></>] as [ClipType, React.ReactNode]] : []),
            ]}
          />
          <select className="sel sm" aria-label="Game" style={{ width: "auto" }} value={filters.game} onChange={(e) => update({ game: e.target.value })}>
            <option value="all">All games</option>
            {[...new Set([...(facets?.games ?? []), ...(filters.game === "all" ? [] : [filters.game])])].map((g) => (
              <option key={g} value={g}>
                {g}
              </option>
            ))}
          </select>
          <select className="sel sm" aria-label="Status" style={{ width: "auto" }} value={filters.status} onChange={(e) => update({ status: e.target.value as ClipFilters["status"] })}>
            {STATUS_OPTIONS.map(([v, l]) => (
              <option key={v} value={v}>
                {l}
              </option>
            ))}
          </select>
          <select className="sel sm" aria-label="Sort" style={{ width: "auto" }} value={filters.sort} onChange={(e) => update({ sort: e.target.value as ClipSort })}>
            {SORT_OPTIONS.map(([v, l]) => (
              <option key={v} value={v}>
                {l}
              </option>
            ))}
          </select>
          <div className="seg" role="group" aria-label="Layout">
            <button type="button" className={filters.view === "grid" ? "on" : undefined} aria-pressed={filters.view === "grid"} aria-label="Grid view" onClick={() => update({ view: "grid" }, true)}>
              <Icon name="grid" size="sm" />
            </button>
            <button type="button" className={filters.view === "list" ? "on" : undefined} aria-pressed={filters.view === "list"} aria-label="List view" onClick={() => update({ view: "list" }, true)}>
              <Icon name="list" size="sm" />
            </button>
          </div>
        </div>
      </section>

      {!data ? (
        <Skeleton style={{ height: 320 }} />
      ) : (
        <div>
          <div className="row" style={{ justifyContent: "space-between", marginBottom: 14 }}>
            <span className="mut">
              Showing <b style={{ color: "var(--ink)" }}>{data.matching}</b> of {data.total}
            </span>
            {active && (
              <Button variant="ghost" size="sm" icon="x" iconSize="sm" onClick={clear}>
                Clear filters
              </Button>
            )}
          </div>
          {data.items.length ? (
            <div className={filters.view === "grid" ? "mgrid" : "mlist"}>
              {data.items.map((c) => (
                <ClipCard key={c.id} clip={c} onOpen={openClip} />
              ))}
            </div>
          ) : (
            <div className="card empty">
              <span className="eic">
                <Icon name="film" size="lg" />
              </span>
              <h4>No clips match these filters</h4>
              <p>Try another game or status, or clear the search. New clips from tonight's stream will show up here automatically.</p>
              <Button onClick={clear}>Clear all filters</Button>
            </div>
          )}
          {data.totalPages > 1 && (
            <div className="row" style={{ justifyContent: "center", marginTop: 18, gap: 12 }}>
              <Button size="sm" icon="left" disabled={data.page <= 1} onClick={() => update({ page: data.page - 1 }, true)}>
                Previous
              </Button>
              <span className="mut">
                Page {data.page} of {data.totalPages}
              </span>
              <Button size="sm" disabled={data.page >= data.totalPages} onClick={() => update({ page: data.page + 1 }, true)}>
                Next
              </Button>
            </div>
          )}
        </div>
      )}

      {clipId && <ClipModal id={clipId} onClose={closeClip} />}
    </>
  );
}
