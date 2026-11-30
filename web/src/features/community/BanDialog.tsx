import { useState } from "react";
import { Button } from "../../components/ui/Button";
import { Modal } from "../../components/ui/Modal";
import { TextField } from "../../components/ui/TextField";
import { useToast } from "../../components/ui/Toast";
import { ApiError } from "../../lib/api/client";
import { useMemberAction, type MemberDetail } from "./api";
import { appliedOn } from "./format";

/** "Ban {name}?": a ban needs a reason of 1–200 characters before it goes to Twitch (and Discord when linked). */
export function BanDialog({ member, onClose }: { member: MemberDetail; onClose: () => void }) {
  const action = useMemberAction(member.id);
  const toast = useToast();
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | undefined>();
  const submit = () => {
    const r = reason.trim();
    if (!r) {
      setError("Give a reason for the ban");
      return;
    }
    if (r.length > 200) {
      setError("Keep the reason under 200 characters");
      return;
    }
    action.mutate(
      { kind: "ban", reason: r },
      {
        onSuccess: (res) => {
          toast({ kind: "ok", title: `${member.name} is banned`, body: member.twitchLogin ? appliedOn(res) : "Sent to Discord." });
          onClose();
        },
        onError: (e) => setError(e instanceof ApiError ? (e.errors?.reason?.[0] ?? e.detail ?? e.title) : "Something went wrong. Try again."),
      },
    );
  };
  return (
    <Modal
      title={`Ban ${member.name}?`}
      description={!member.twitchLogin ? "They are banned from the Discord server. You can unban them later." : member.linked ? "They are banned on Twitch and on Discord. You can unban them later." : "They are banned on Twitch. You can unban them later."}
      width="narrow"
      onClose={onClose}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          <Button variant="danger" icon="ban" iconSize="sm" loading={action.isPending} onClick={submit}>
            Ban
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
        <TextField label="Reason" placeholder="e.g. Spam links after a warning" value={reason} error={error} maxLength={220} onChange={(e) => setReason(e.target.value)} />
      </form>
    </Modal>
  );
}
