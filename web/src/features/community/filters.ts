export type RoleFilter = "all" | "mod" | "vip" | "sub" | "follower" | "banned";

export interface MemberFilters {
  q: string;
  role: RoleFilter;
  page: number;
}

export const ROLE_FILTERS: [RoleFilter, string][] = [
  ["all", "All"],
  ["mod", "Mods"],
  ["vip", "VIPs"],
  ["sub", "Subs"],
  ["follower", "Followers"],
  ["banned", "Banned"],
];

/** Reads the members filters from the page URL; anything unknown becomes the default. */
export function parseMemberFilters(params: URLSearchParams): MemberFilters {
  const role = params.get("role");
  const page = Number(params.get("page"));
  return {
    q: params.get("q") ?? "",
    role: ROLE_FILTERS.some(([r]) => r === role) ? (role as RoleFilter) : "all",
    page: Number.isInteger(page) && page > 1 ? page : 1,
  };
}

/** The non-default filters, in a stable order. */
export function toMemberParams(f: MemberFilters): URLSearchParams {
  const p = new URLSearchParams();
  if (f.q.trim()) p.set("q", f.q.trim());
  if (f.role !== "all") p.set("role", f.role);
  if (f.page > 1) p.set("page", String(f.page));
  return p;
}
