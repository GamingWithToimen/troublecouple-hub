import { useSearchParams } from "react-router";
import { Avatar } from "../../components/ui/Avatar";
import { Badge } from "../../components/ui/Badge";
import { Button } from "../../components/ui/Button";
import { Card, CardHeader } from "../../components/ui/Card";
import { EmptyState } from "../../components/ui/EmptyState";
import { Icon } from "../../components/ui/Icon";
import { SegmentedControl } from "../../components/ui/SegmentedControl";
import { Skeleton } from "../../components/ui/Skeleton";
import { thousands } from "../../lib/format";
import { useMembers, type MemberRow } from "./api";
import { ROLE_FILTERS, toMemberParams, type MemberFilters, type RoleFilter } from "./filters";
import { lastSeen, sinceLabel } from "./format";

export const RoleBadge = ({ role }: { role: MemberRow["role"] }) =>
  role === "discord" ? <Badge tone="blue">Discord</Badge> : role === "viewer" ? <span className="bd">Viewer</span> : <Badge role={role} />;

/** The members table (prototype memberRows); filters and the open member live in the URL. */
export function MembersCard({ filters }: { filters: MemberFilters }) {
  const [params, setParams] = useSearchParams();
  const list = useMembers(filters);
  const now = new Date();
  const update = (change: Partial<MemberFilters>) => {
    const next = toMemberParams({ ...filters, page: 1, ...change });
    const open = params.get("member");
    if (open) next.set("member", open);
    setParams(next, { replace: true });
  };
  const openMember = (id: string) => {
    const next = new URLSearchParams(params);
    next.set("member", id);
    setParams(next);
  };
  const data = list.data;
  return (
    <Card>
      <CardHeader
        title="Members"
        action={
          <div className="withicon" style={{ width: "min(240px,100%)" }}>
            <Icon name="search" />
            <input className="in" type="search" placeholder="Find a member" aria-label="Find a member" value={filters.q} onChange={(e) => update({ q: e.target.value })} style={{ height: 36 }} />
          </div>
        }
      />
      <div style={{ marginBottom: 14 }}>
        <SegmentedControl<RoleFilter> label="Role" value={filters.role} options={ROLE_FILTERS} onChange={(role) => update({ role })} />
      </div>
      {list.isPending ? (
        <Skeleton style={{ height: 240 }} />
      ) : !data || data.items.length === 0 ? (
        filters.q ? (
          <EmptyState icon="search" title="No members found">
            {`Nobody called "${filters.q}" in this group. Check the spelling or switch to All.`}
          </EmptyState>
        ) : (
          <EmptyState icon="users" title={filters.role === "all" ? "No members yet" : `No ${ROLE_FILTERS.find(([r]) => r === filters.role)?.[1] ?? "members"} yet`}>
            People show up here as they follow, subscribe or join the Discord.
          </EmptyState>
        )
      ) : (
        <>
          <div className="tw">
            <table className="stack">
              <thead>
                <tr>
                  <th>Member</th>
                  <th>Role</th>
                  <th className="hide-m">Since</th>
                  <th className="r hide-m" title="Watch hours (est.)">
                    Watch hours
                  </th>
                  <th className="r">Last seen</th>
                </tr>
              </thead>
              <tbody>
                {data.items.map((m) => {
                  const seen = lastSeen(m.lastSeenAt, m.online, now);
                  return (
                    <tr key={m.id} className="click" tabIndex={0} data-member={m.id} onClick={() => openMember(m.id)} onKeyDown={(e) => e.key === "Enter" && openMember(m.id)}>
                      <td>
                        <div className="who">
                          <Avatar name={m.name} size="sm" presence={m.online ? "on" : "off"} />
                          <b>{m.name}</b>
                        </div>
                      </td>
                      <td>
                        <RoleBadge role={m.role} />
                      </td>
                      <td className="hide-m nw dim">{sinceLabel(m.since)}</td>
                      <td className="r num hide-m">{thousands(m.watchHours)}</td>
                      <td className={m.online ? "r nw" : "r nw dim"} style={m.online ? { color: "#7ee2a2" } : undefined}>
                        {seen}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
          {data.totalPages > 1 && (
            <div className="row" data-added style={{ justifyContent: "space-between", marginTop: 14 }}>
              <span className="dim">
                Page {data.page} of {data.totalPages} · {thousands(data.total)} members
              </span>
              <div className="row" style={{ gap: 6 }}>
                <Button size="sm" icon="left" label="Previous page" disabled={data.page <= 1} onClick={() => update({ page: data.page - 1 })} />
                <Button size="sm" icon="right" label="Next page" disabled={data.page >= data.totalPages} onClick={() => update({ page: data.page + 1 })} />
              </div>
            </div>
          )}
        </>
      )}
    </Card>
  );
}
