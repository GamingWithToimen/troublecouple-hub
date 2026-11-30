import { useEffect, useId, useRef, useState } from "react";
import { Avatar } from "../../components/ui/Avatar";
import { Badge } from "../../components/ui/Badge";
import { Button } from "../../components/ui/Button";
import { Icon, type IconName } from "../../components/ui/Icon";
import { Skeleton } from "../../components/ui/Skeleton";
import { useToast } from "../../components/ui/Toast";
import { useQueryClient } from "@tanstack/react-query";
import { ApiError, apiSend } from "../../lib/api/client";
import { thousands } from "../../lib/format";
import { COMMUNITY, useAddNote, useLinkDiscord, useMember, useMemberAction, type MemberAction, type MemberActionResult, type MemberDetail } from "./api";
import { BanDialog } from "./BanDialog";
import { ago, appliedOn, lastSeen, sinceLabel } from "./format";
import { LinkDiscordDialog } from "./LinkDiscordDialog";
import { RoleBadge } from "./MembersCard";

const ACTIVITY_ICONS: Record<string, IconName> = {
  follow: "heart",
  subscribe: "star",
  resubscribe: "star",
  gift_subs: "gift",
  raid: "zap",
  discord_join: "discord",
  chat: "msg",
};

const FOCUSABLE = 'a[href],button:not([disabled]),input:not([disabled]),textarea:not([disabled]),[tabindex]:not([tabindex="-1"])';

const errorText = (e: unknown) => (e instanceof ApiError ? (e.detail ?? e.title) : "Something went wrong. Try again.");

/** The prototype memberDrawer: stats, recent activity, private notes and the moderation actions. */
export function MemberDrawer({ memberId, onClose }: { memberId: string; onClose: () => void }) {
  const query = useMember(memberId);
  const m = query.data;
  const titleId = useId();
  const box = useRef<HTMLElement>(null);
  const [dialog, setDialog] = useState<"ban" | "link" | null>(null);

  useEffect(() => {
    if (dialog) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === "Escape") onClose();
      if (e.key !== "Tab" || !box.current) return;
      const items = [...box.current.querySelectorAll<HTMLElement>(FOCUSABLE)];
      const [head, tail] = [items[0], items[items.length - 1]];
      if (e.shiftKey && document.activeElement === head) {
        e.preventDefault();
        tail?.focus();
      } else if (!e.shiftKey && document.activeElement === tail) {
        e.preventDefault();
        head?.focus();
      }
    };
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, [onClose, dialog]);

  useEffect(() => {
    box.current?.querySelector<HTMLElement>(".ib")?.focus();
  }, []);

  return (
    <div className="overlay" style={{ padding: 0 }} onMouseDown={(e) => e.target === e.currentTarget && onClose()}>
      <aside ref={box} className="drawer" role="dialog" aria-modal="true" aria-labelledby={titleId}>
        <div className="mhd" style={{ paddingBottom: 16, borderBottom: "1px solid var(--line)" }}>
          <div className="row" style={{ gap: 14, flexWrap: "nowrap", marginRight: "auto" }}>
            {m && <Avatar name={m.name} size="lg" presence={m.online ? "on" : "off"} />}
            <div>
              <h3 id={titleId}>{m?.name ?? "Member"}</h3>
              {m && (
                <div className="row" style={{ gap: 6, marginTop: 6 }}>
                  <RoleBadge role={m.role} />
                  {m.subMonths > 0 && <Badge role="sub">{`${m.subMonths} months subbed`}</Badge>}
                  {m.linked && <Badge tone="blue">{m.discordUsername ?? "Discord"}</Badge>}
                </div>
              )}
            </div>
          </div>
          <button type="button" className="ib" aria-label="Close" onClick={onClose}>
            <Icon name="x" />
          </button>
        </div>
        {!m ? (
          <div className="mbd" style={{ flex: 1 }}>
            {query.isError ? <p className="mut">{errorText(query.error)}</p> : <Skeleton style={{ height: 240 }} />}
          </div>
        ) : (
          <>
            <DrawerBody m={m} />
            <DrawerActions m={m} onBan={() => setDialog("ban")} onLink={() => setDialog("link")} />
          </>
        )}
      </aside>
      {m && dialog === "ban" && <BanDialog member={m} onClose={() => setDialog(null)} />}
      {m && dialog === "link" && <LinkDiscordDialog member={m} onClose={() => setDialog(null)} />}
    </div>
  );
}

function DrawerBody({ m }: { m: MemberDetail }) {
  const stats: [string, string][] = [
    ["Watch hours", thousands(Math.round(m.watchHours))],
    ["Chat messages", thousands(m.chatMessages)],
    ["Following since", sinceLabel(m.since)],
    ["Last seen", lastSeen(m.lastSeenAt, m.online)],
  ];
  return (
    <div className="mbd" style={{ flex: 1, overflowY: "auto" }}>
      <div className="g c2" style={{ gap: 10, marginBottom: 18 }}>
        {stats.map(([label, value]) => (
          <div key={label} style={{ background: "var(--s2)", borderRadius: 10, padding: "10px 12px" }}>
            <div className="dim" style={{ fontSize: 12 }} title={label === "Watch hours" ? "Watch hours (est.)" : undefined}>
              {label}
            </div>
            <b>{value}</b>
          </div>
        ))}
      </div>
      <div className="lbl" style={{ marginBottom: 8 }}>
        Recent activity
      </div>
      {m.activity.length === 0 ? (
        <p className="mut" style={{ fontSize: 13 }}>
          Nothing yet. Follows, subs, raids and Discord joins show up here.
        </p>
      ) : (
        m.activity.map((a, i) => (
          <div key={i} className="li">
            <span className="nico">
              <Icon name={ACTIVITY_ICONS[a.type] ?? "user"} size="sm" />
            </span>
            <div className="tx">
              <b style={{ fontWeight: 500, whiteSpace: "normal" }}>{a.text}</b>
              <span>{ago(a.at)}</span>
            </div>
          </div>
        ))
      )}
      <Notes m={m} />
    </div>
  );
}

/** Notes list plus the "Private mod note" field; a note is saved on Enter or when the field loses focus. */
function Notes({ m }: { m: MemberDetail }) {
  const add = useAddNote(m.id);
  const toast = useToast();
  const client = useQueryClient();
  const [draft, setDraft] = useState("");
  // Closing the drawer (Escape, overlay) does not blur the field: a typed note is saved on the way out too.
  const latest = useRef("");
  useEffect(
    () => () => {
      const body = latest.current.trim();
      if (body && body.length <= 500) void apiSend("POST", `/api/members/${m.id}/notes`, { body }).then(() => client.invalidateQueries({ queryKey: COMMUNITY }));
    },
    [m.id, client],
  );
  const [error, setError] = useState<string | null>(null);
  const save = () => {
    const body = draft.trim();
    if (!body || add.isPending) return;
    if (body.length > 500) {
      setError("Keep the note under 500 characters");
      return;
    }
    setError(null);
    latest.current = ""; // already on its way; closing now must not send it twice
    add.mutate(body, {
      onSuccess: () => {
        latest.current = "";
        setDraft("");
        toast({ kind: "ok", title: "Note saved", body: "Only your team can see it." });
      },
      onError: (e) => setError(errorText(e)),
    });
  };
  return (
    <>
      {m.notes.length > 0 && (
        <div style={{ marginTop: 18 }}>
          <div className="lbl" style={{ marginBottom: 8 }}>
            Notes
          </div>
          {m.notes.map((n) => (
            <div key={n.id} className="li">
              <span className="nico">
                <Icon name="lock" size="sm" />
              </span>
              <div className="tx">
                <b style={{ fontWeight: 500, whiteSpace: "normal" }}>{n.body}</b>
                <span>
                  {n.author} · {ago(n.at)}
                </span>
              </div>
            </div>
          ))}
        </div>
      )}
      <div className={error ? "fld bad" : "fld"} style={{ marginTop: 18 }}>
        <label htmlFor={`note-${m.id}`}>Private mod note</label>
        <textarea
          className="in"
          id={`note-${m.id}`}
          rows={2}
          placeholder="Only visible to your team"
          value={draft}
          maxLength={600}
          onChange={(e) => {
            setDraft(e.target.value);
            latest.current = e.target.value;
          }}
          onBlur={save}
          onKeyDown={(e) => {
            if (e.key === "Enter" && !e.shiftKey) {
              e.preventDefault();
              save();
            }
          }}
        />
        {error && (
          <span className="msg">
            <Icon name="alert" size="sm" />
            {error}
          </span>
        )}
      </div>
    </>
  );
}

function DrawerActions({ m, onBan, onLink }: { m: MemberDetail; onBan: () => void; onLink: () => void }) {
  const action = useMemberAction(m.id);
  const unlink = useLinkDiscord(m.id);
  const toast = useToast();
  // A Discord-only member is acted on through TC Bot; the role here follows once Discord confirms it.
  const discordOnly = !m.twitchLogin;
  const where = (r: MemberActionResult) => (discordOnly ? "Sent to Discord." : appliedOn(r));
  const run = (a: MemberAction, done: (r: MemberActionResult) => { title: string; body?: string }) =>
    action.mutate(a, {
      onSuccess: (r) => toast({ kind: "ok", ...done(r) }),
      onError: (e) => toast({ kind: "err", title: "That didn't work", body: errorText(e) }),
    });
  const vip = m.role === "vip";
  const banned = m.role === "banned";
  return (
    <div className="mft" style={{ flexWrap: "wrap" }}>
      {discordOnly ? null : m.linked ? (
        <Button
          variant="ghost"
          size="sm"
          icon="link"
          className="left"
          data-added=""
          loading={unlink.isPending}
          onClick={() =>
            unlink.mutate(null, {
              onSuccess: () => toast({ kind: "ok", title: `${m.name} is unlinked from Discord`, body: "Their Discord account shows as its own member again." }),
              onError: (e) => toast({ kind: "err", title: "That didn't work", body: errorText(e) }),
            })
          }
        >
          Unlink Discord
        </Button>
      ) : (
        <Button variant="ghost" size="sm" icon="link" className="left" data-added="" onClick={onLink}>
          Link Discord
        </Button>
      )}
      {!banned && m.role !== "mod" && (
        <Button
          icon="star"
          iconSize="sm"
          disabled={action.isPending}
          onClick={() =>
            run({ kind: "vip", on: !vip }, (r) =>
              vip
                ? { title: `${m.name} is no longer a VIP`, body: where(r) }
                : {
                    title: `${m.name} is now a VIP`,
                    body: discordOnly ? "They get the VIP role on Discord." : r.discord ? "They get the VIP badge on Twitch and the VIP role on Discord." : "They get the VIP badge on Twitch.",
                  },
            )
          }
        >
          {vip ? "Remove VIP" : "Give VIP"}
        </Button>
      )}
      {!banned && (
        <Button disabled={action.isPending} onClick={() => run({ kind: "timeout", durationSec: 600 }, (r) => ({ title: `${m.name} timed out for 10 minutes`, body: where(r) }))}>
          Timeout
        </Button>
      )}
      {banned ? (
        <Button disabled={action.isPending} onClick={() => run({ kind: "unban" }, (r) => ({ title: `${m.name} is unbanned`, body: where(r) }))}>
          Unban
        </Button>
      ) : (
        <Button variant="danger" icon="ban" iconSize="sm" onClick={onBan}>
          Ban
        </Button>
      )}
    </div>
  );
}
