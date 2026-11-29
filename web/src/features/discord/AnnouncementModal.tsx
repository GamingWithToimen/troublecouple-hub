import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { Link, useSearchParams } from "react-router";
import { fmt } from "../../components/data/LineChart";
import { Button } from "../../components/ui/Button";
import { cx } from "../../components/ui/cx";
import { Icon } from "../../components/ui/Icon";
import { Modal } from "../../components/ui/Modal";
import { Skeleton } from "../../components/ui/Skeleton";
import { useToast } from "../../components/ui/Toast";
import { ApiError, apiSend } from "../../lib/api/client";
import { useUpcoming } from "../streams/api";
import { ft } from "../streams/format";
import { useDiscordConnected, useDiscordNotifications, useDiscordServer } from "./api";

interface AnnouncementBody {
  channelId: string;
  mention: string;
  message: string;
  confirmEveryone: boolean;
}

/** Opens the announcement modal from anywhere (Create menu, Overview quick action): `?announce=1`. */
export function AnnouncementHost() {
  const [params, setParams] = useSearchParams();
  if (params.get("announce") !== "1") return null;
  const close = () => {
    const next = new URLSearchParams(params);
    next.delete("announce");
    setParams(next, { replace: true });
  };
  return <AnnouncementModal onClose={close} />;
}

/** Prototype "Post a Discord announcement": TC Bot posts it as an embed in the channel you pick. */
export function AnnouncementModal({ onClose }: { onClose: () => void }) {
  const connected = useDiscordConnected();
  const settings = useDiscordNotifications(connected).data;
  if (!connected) {
    return (
      <Modal title="Post a Discord announcement" onClose={onClose} footer={<Button variant="ghost" onClick={onClose}>Close</Button>}>
        <div className="empty" style={{ padding: "16px 8px" }}>
          <h4>Discord is not connected</h4>
          <p style={{ fontSize: 13 }}>Connect your server to post announcements from the hub.</p>
          <Link className="btn discord sm" to="/settings/integrations?discord=start" onClick={onClose}>
            Connect Discord
          </Link>
        </div>
      </Modal>
    );
  }
  if (!settings) {
    return (
      <Modal title="Post a Discord announcement" description="TC Bot posts it as an embed in the channel you pick." onClose={onClose}>
        <Skeleton style={{ height: 180 }} />
      </Modal>
    );
  }
  return <AnnouncementForm channels={settings.channels} roles={settings.roles} savedMention={settings.mention} onClose={onClose} />;
}

function AnnouncementForm({ channels, roles, savedMention, onClose }: { channels: { id: string; name: string }[]; roles: { id: string; name: string }[]; savedMention: string; onClose: () => void }) {
  const toast = useToast();
  const members = useDiscordServer(true).data?.members;
  const next = useUpcoming().data?.find((s) => s.status === "scheduled");
  // One key per opened modal: a double click or a retry after a lost answer posts once (api.md §1).
  const [key] = useState(() => crypto.randomUUID());
  const [channelId, setChannelId] = useState(channels.find((c) => c.name === "announcements")?.id ?? channels[0]?.id ?? "");
  const [mention, setMention] = useState(savedMention.startsWith("role:") ? savedMention : "none");
  const [message, setMessage] = useState(next ? `Tonight at ${ft(new Date(next.startsAt))}: ${next.title}! Who is staying up with us?` : "We're going live soon! Who is joining us?");
  const [confirm, setConfirm] = useState(false);
  const [tried, setTried] = useState(false);
  const post = useMutation({
    mutationFn: (body: AnnouncementBody) => apiSend<{ id: string; channel: string }>("POST", "/api/discord/announcements", body, { "Idempotency-Key": key }),
  });

  const empty = !message.trim();
  const needsConfirm = mention === "everyone" && !confirm;
  const send = () => {
    setTried(true);
    if (empty || needsConfirm || !channelId) return;
    post.mutate(
      { channelId, mention, message, confirmEveryone: confirm },
      {
        onSuccess: (r) => {
          toast({ kind: "ok", title: "Announcement posted", body: `TC Bot posted in ${r.channel}.` });
          onClose();
        },
        onError: (e) => toast({ kind: "err", title: "Could not post the announcement", body: e instanceof ApiError ? (Object.values(e.errors ?? {})[0]?.[0] ?? e.title) : e.message }),
      },
    );
  };

  return (
    <Modal
      title="Post a Discord announcement"
      description="TC Bot posts it as an embed in the channel you pick."
      onClose={onClose}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          <Button variant="discord" icon="discord" iconSize="sm" loading={post.isPending} onClick={send}>
            Post now
          </Button>
        </>
      }
    >
      <form className="frm" noValidate onSubmit={(e) => e.preventDefault()}>
        <div className="two">
          <div className="fld">
            <label htmlFor="ac">Channel</label>
            <select id="ac" className="sel" value={channelId} onChange={(e) => setChannelId(e.target.value)}>
              {channels.map((c) => (
                <option key={c.id} value={c.id}>
                  #{c.name}
                </option>
              ))}
            </select>
          </div>
          <div className="fld">
            <label htmlFor="ar">Mention</label>
            <select id="ar" className="sel" value={mention} onChange={(e) => setMention(e.target.value)}>
              {roles.map((r) => (
                <option key={r.id} value={`role:${r.id}`}>
                  @{r.name}
                </option>
              ))}
              <option value="none">No mention</option>
              <option value="everyone">@everyone</option>
            </select>
          </div>
        </div>
        {mention === "everyone" && (
          <label className={cx("row", tried && needsConfirm && "bad")} style={{ gap: 8 }}>
            <input type="checkbox" className="chk" checked={confirm} onChange={(e) => setConfirm(e.target.checked)} aria-label="Notify everyone" />
            <span>
              This notifies all {members !== undefined ? fmt(members) : "the"} members.
            </span>
          </label>
        )}
        <div className={cx("fld", tried && empty && "bad")} id="f-am">
          <label htmlFor="am">Message</label>
          <textarea id="am" className="in" rows={4} maxLength={2000} value={message} onChange={(e) => setMessage(e.target.value)} />
          <span className="msg">
            <Icon name="alert" size="sm" />
            Write a message first
          </span>
        </div>
      </form>
    </Modal>
  );
}
