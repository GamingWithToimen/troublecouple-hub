import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { Alert } from "../../components/ui/Alert";
import { Button } from "../../components/ui/Button";
import { Icon } from "../../components/ui/Icon";
import { Modal } from "../../components/ui/Modal";
import { TextField } from "../../components/ui/TextField";
import { ApiError, apiSend } from "../../lib/api/client";
import type { Stream } from "./api";

/**
 * Decision D30 (not in the prototype): clip a moment of an ended stream from its Twitch recording, with Twitch's
 * Create Clip From VOD (open beta). The moment is where the clip ends, counted from the start of the stream.
 */
export function ClipFromVodModal({ stream, onClose }: { stream: Stream; onClose: () => void }) {
  const [end, setEnd] = useState("");
  const [duration, setDuration] = useState("30");
  const [title, setTitle] = useState(stream.title.slice(0, 140));
  const make = useMutation({
    mutationFn: () => apiSend<{ id: string; editUrl: string }>("POST", `/api/streams/${stream.id}/clip`, { end: end.trim(), duration: Number(duration), title }),
  });
  const fieldError = (f: string) => (make.error instanceof ApiError ? make.error.errors?.[f]?.[0] : undefined);
  const problem = make.error instanceof ApiError && !make.error.errors ? make.error.title : make.error && !(make.error instanceof ApiError) ? make.error.message : null;

  return (
    <Modal
      title="Clip from the recording"
      description="Twitch keeps past broadcasts for 14 days. The clip arrives in Content & Clips within a few minutes."
      width="narrow"
      onClose={onClose}
      footer={
        make.data ? (
          <Button variant="primary" onClick={onClose}>
            Done
          </Button>
        ) : (
          <>
            <Button variant="ghost" onClick={onClose}>
              Cancel
            </Button>
            <Button variant="primary" icon="scissors" loading={make.isPending} onClick={() => make.mutate()}>
              Make clip
            </Button>
          </>
        )
      }
    >
      {make.data ? (
        <div className="errbox info" role="status">
          <Icon name="check" />
          <div>
            <b>Clip made</b>
            <span>
              Twitch is processing it.{" "}
              <a className="linkish" href={make.data.editUrl} target="_blank" rel="noreferrer" aria-label="Edit the clip on Twitch">
                Edit it on Twitch
              </a>
            </span>
          </div>
        </div>
      ) : (
        <>
          <TextField
            label="Clip ends at"
            placeholder="1:23:45"
            hint="Time into the stream, h:mm:ss"
            value={end}
            onChange={(e) => setEnd(e.target.value)}
            error={fieldError("end")}
          />
          <TextField
            label="Length (seconds)"
            type="number"
            min={5}
            max={60}
            value={duration}
            onChange={(e) => setDuration(e.target.value)}
            error={fieldError("duration")}
          />
          <TextField label="Title" maxLength={140} value={title} onChange={(e) => setTitle(e.target.value)} error={fieldError("title")} />
          {problem && (
            <Alert tone="error" title="Could not make the clip">
              {problem}
            </Alert>
          )}
          <p className="dim" style={{ fontSize: 13 }}>
            This uses Twitch&apos;s new Clip From VOD feature, still in beta: the clip can start a moment off.
          </p>
        </>
      )}
    </Modal>
  );
}
