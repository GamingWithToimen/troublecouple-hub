import type { ClipStatus } from "./api";

export type ClipType = "all" | "clip" | "highlight" | "upload";
export type ClipSort = "new" | "views" | "fast";

export interface ClipFilters {
  q: string;
  type: ClipType;
  game: string;
  status: "all" | ClipStatus;
  sort: ClipSort;
  view: "grid" | "list";
  page: number;
}

export const DEFAULT_FILTERS: ClipFilters = { q: "", type: "all", game: "all", status: "all", sort: "new", view: "grid", page: 1 };

const TYPES: ClipType[] = ["all", "clip", "highlight", "upload"];
const STATUSES: ClipFilters["status"][] = ["all", "published", "processing", "draft", "archived"];
const SORTS: ClipSort[] = ["new", "views", "fast"];

const pick = <T extends string>(value: string | null, allowed: T[], fallback: T): T => (allowed.includes(value as T) ? (value as T) : fallback);

/** Reads the filters from the page URL; anything unknown (a hand-edited link) becomes the default. */
export function parseFilters(params: URLSearchParams): ClipFilters {
  const page = Number(params.get("page"));
  return {
    q: params.get("q") ?? "",
    type: pick(params.get("type"), TYPES, "all"),
    game: params.get("game") || "all",
    status: pick(params.get("status"), STATUSES, "all"),
    sort: pick(params.get("sort"), SORTS, "new"),
    view: params.get("view") === "list" ? "list" : "grid",
    page: Number.isInteger(page) && page > 1 ? page : 1,
  };
}

/** The non-default filters, in a stable order, for the page URL (with view) or the API (without). */
export function toParams(f: ClipFilters, { withView = true } = {}): URLSearchParams {
  const p = new URLSearchParams();
  // The page URL keeps the search as typed (a trailing space is part of typing "two words"); the API gets it trimmed.
  if (f.q.trim()) p.set("q", withView ? f.q : f.q.trim());
  if (f.type !== "all") p.set("type", f.type);
  if (f.game !== "all") p.set("game", f.game);
  if (f.status !== "all") p.set("status", f.status);
  if (f.sort !== "new") p.set("sort", f.sort);
  if (f.page > 1) p.set("page", String(f.page));
  if (withView && f.view !== "grid") p.set("view", f.view);
  return p;
}

export const hasFilters = (f: ClipFilters) => Boolean(f.q.trim()) || f.type !== "all" || f.game !== "all" || f.status !== "all";
