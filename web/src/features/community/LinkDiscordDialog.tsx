import { useState } from "react";
import { Avatar } from "../../components/ui/Avatar";
import { Button } from "../../components/ui/Button";
import { Modal } from "../../components/ui/Modal";
import { TextField } from "../../components/ui/TextField";
import { useToast } from "../../components/ui/Toast";
import { ApiError } from "../../lib/api/client";
import { useDiscordPick, useLinkDiscord, type MemberDetail } from "./api";
import { sinceLabel } from "./format";

/** Manual linking (D7): pick the Discord-only member that is the same person as this Twitch member. */
export function LinkDiscordDialog({ member, onClose }: { member: MemberDetail; onClose: () => void }) {
  const [q, setQ] = useState("");
  const pick = useDiscordPick(q.trim(), true);
  const link = useLinkDiscord(member.id);
  const toast = useToast();
  const [error, setError] = useState<string | null>(null);
  const choose = (id: string, name: string) =>
    link.mutate(id, {
      onSuccess: () => {
        toast({ kind: "ok", title: `${member.name} is linked to ${name}`, body: "VIP, timeouts and bans now apply on Discord too." });
        onClose();
      },
      onError: (e) => setError(e instanceof ApiError ? (e.detail ?? e.title) : "Something went wrong. Try again."),
    });
  const list = pick.data ?? [];
  return (
    <Modal title={`Link ${member.name} to Discord`} description="Only Discord members who are not linked yet are listed." width="narrow" onClose={onClose}>
      <TextField label="Find a Discord member" type="search" icon="search" value={q} onChange={(e) => setQ(e.target.value)} error={error ?? undefined} />
      <div style={{ marginTop: 12, maxHeight: 300, overflowY: "auto" }}>
        {pick.isPending ? (
          <p className="mut">Loading Discord members…</p>
        ) : list.length === 0 ? (
          <p className="mut">{q ? `Nobody called "${q}" on Discord.` : "No Discord members to link."}</p>
        ) : (
          list.map((d) => (
            <div key={d.id} className="li">
              <Avatar name={d.name} size="sm" />
              <div className="tx">
                <b>{d.name}</b>
                <span>{d.joinedAt ? `Joined ${sinceLabel(d.joinedAt)}` : "On Discord"}</span>
              </div>
              <Button size="sm" disabled={link.isPending} aria-label={`Link ${d.name}`} onClick={() => choose(d.id, d.name)}>
                Link
              </Button>
            </div>
          ))
        )}
      </div>
    </Modal>
  );
}
