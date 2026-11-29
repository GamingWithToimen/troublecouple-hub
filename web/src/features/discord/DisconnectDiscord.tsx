import { useState } from "react";
import { Button } from "../../components/ui/Button";
import { Icon } from "../../components/ui/Icon";
import { Modal } from "../../components/ui/Modal";

const EFFECTS = ["TC Bot stops posting go-live alerts", "Subscriber roles stop syncing", "The Discord page shows a connect prompt"];

/** Prototype disconnectFlow('discord'), plus the choice to remove TC Bot from the server (integrations.md §5). */
export function DisconnectDiscord({ busy, onConfirm, onClose }: { busy: boolean; onConfirm: (leaveServer: boolean) => void; onClose: () => void }) {
  const [leave, setLeave] = useState(false);
  return (
    <Modal
      title="Disconnect Discord?"
      width="narrow"
      onClose={onClose}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            Keep connected
          </Button>
          <Button variant="danger" loading={busy} onClick={() => onConfirm(leave)}>
            Disconnect
          </Button>
        </>
      }
    >
      <p className="mut" style={{ marginBottom: 12 }}>
        While Discord is disconnected:
      </p>
      {EFFECTS.map((e) => (
        <div key={e} className="perm">
          <span style={{ color: "#ff8a8a" }}>
            <Icon name="x" size="sm" />
          </span>
          {e}
        </div>
      ))}
      <label className="row" style={{ gap: 8, marginTop: 14 }} data-added="leave-server">
        <input type="checkbox" className="chk" checked={leave} onChange={(e) => setLeave(e.target.checked)} />
        Also remove TC Bot from the server
      </label>
    </Modal>
  );
}
