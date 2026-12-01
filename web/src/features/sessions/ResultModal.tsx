import { useState } from "react";
import { Alert } from "../../components/ui/Alert";
import { Button } from "../../components/ui/Button";
import { Icon } from "../../components/ui/Icon";
import { Modal } from "../../components/ui/Modal";
import { Skeleton } from "../../components/ui/Skeleton";
import { ApiError } from "../../lib/api/client";
import { useSessionDetail, useSessionResult, type SessionDetail } from "./api";

/** D12: after a session, the host or a sessions.write user records the result and an MVP from the players. */
export function ResultModal({ id, onClose, onSaved }: { id: string; onClose: () => void; onSaved: (s: SessionDetail) => void }) {
  const s = useSessionDetail(id).data;
  const save = useSessionResult();
  const [result, setResult] = useState<string | null>(null);
  const [mvp, setMvp] = useState<string | null>(null);
  const server = save.error instanceof ApiError ? (save.error.errors ?? {}) : {};
  // The domain names the MVP field "mvp".
  const errors = { result: server.result, mvpParticipantId: server.mvpParticipantId ?? server.mvp };
  const other = save.error instanceof ApiError && !save.error.errors ? save.error : null;

  if (!s) {
    return (
      <Modal title="Add result" onClose={onClose}>
        <Skeleton style={{ height: 160 }} />
      </Modal>
    );
  }

  const text = result ?? s.result ?? "";
  const chosen = mvp ?? s.playersAll.find((p) => p.name === s.mvp?.name)?.participantId ?? "";
  return (
    <Modal
      title="Add result"
      description={s.title}
      width="narrow"
      onClose={onClose}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          <Button
            variant="primary"
            loading={save.isPending}
            onClick={() => save.mutate({ id: s.id, result: text.trim(), mvpParticipantId: chosen || null }, { onSuccess: onSaved })}
          >
            Save result
          </Button>
        </>
      }
    >
      <div className="frm">
        {other && (
          <Alert tone="error" title={other.title}>
            {other.detail ?? "Try again in a moment."}
          </Alert>
        )}
        <div className={errors.result ? "fld bad" : "fld"}>
          <label htmlFor="sr-result">Result</label>
          <input className="in" id="sr-result" maxLength={200} value={text} placeholder="e.g. 3 of 4 missions cleared" onChange={(e) => setResult(e.target.value)} />
          <span className="msg">
            <Icon name="alert" size="sm" />
            {errors.result?.[0]}
          </span>
        </div>
        <div className={errors.mvpParticipantId ? "fld bad" : "fld"}>
          <label htmlFor="sr-mvp">MVP</label>
          <select className="sel" id="sr-mvp" value={chosen} onChange={(e) => setMvp(e.target.value)}>
            <option value="">No MVP</option>
            {s.playersAll.map((p) => (
              <option key={p.participantId} value={p.participantId}>
                {p.name}
              </option>
            ))}
          </select>
          <span className="msg">
            <Icon name="alert" size="sm" />
            {errors.mvpParticipantId?.[0]}
          </span>
        </div>
      </div>
    </Modal>
  );
}
