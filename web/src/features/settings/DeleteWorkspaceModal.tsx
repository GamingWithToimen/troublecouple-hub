import { useState } from "react";
import { Button } from "../../components/ui/Button";
import { Icon } from "../../components/ui/Icon";
import { Modal } from "../../components/ui/Modal";
import { TextField } from "../../components/ui/TextField";

const EFFECTS = [
  "All schedules, sessions, clips, community notes and settings are deleted",
  "The Twitch connection is removed and TC Bot leaves your Discord server",
  "You are signed out; the next sign-in starts the setup again",
];

/**
 * Delete workspace (Phase 11, owner's decision 4 Dec 2026). The button stays disabled until the workspace name is
 * typed exactly, so a slip of the mouse cannot delete everything.
 */
export function DeleteWorkspaceModal({ name, busy, error, onConfirm, onClose }: { name: string; busy: boolean; error?: string; onConfirm: (typed: string) => void; onClose: () => void }) {
  const [typed, setTyped] = useState("");
  const matches = typed.trim() === name;
  return (
    <Modal
      title="Delete workspace?"
      width="narrow"
      onClose={onClose}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            Keep workspace
          </Button>
          <Button variant="danger" icon="trash" loading={busy} disabled={!matches} onClick={() => onConfirm(typed.trim())}>
            Delete workspace
          </Button>
        </>
      }
    >
      <p className="mut" style={{ marginBottom: 12 }}>
        This cannot be undone in the hub. Twitch and Discord data stay on those platforms.
      </p>
      {EFFECTS.map((e) => (
        <div key={e} className="perm">
          <span style={{ color: "#ff8a8a" }}>
            <Icon name="x" size="sm" />
          </span>
          {e}
        </div>
      ))}
      <div style={{ marginTop: 16 }}>
        <TextField label={`Type ${name} to confirm`} value={typed} onChange={(e) => setTyped(e.target.value)} autoComplete="off" spellCheck={false} error={error} />
      </div>
    </Modal>
  );
}
