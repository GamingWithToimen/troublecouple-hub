import { Link } from "react-router";
import { Card, CardHeader } from "../../components/ui/Card";
import { Icon } from "../../components/ui/Icon";
import { useToast } from "../../components/ui/Toast";
import { useDiscordModeration, useSaveModeration, type DiscordModeration } from "./api";

const TOOLS: [keyof Omit<DiscordModeration, "verificationLevel">, string, string][] = [
  ["automodFilter", "AutoMod filter", "Hold harassment and slurs for review"],
  ["blockUnknownLinks", "Block unknown links", "Only allow links from mods, VIPs and subs"],
  ["capsFilter", "Excessive caps filter", "Hide messages that are more than 70% capitals"],
  ["raidProtection", "Raid protection", "Lock new joins for 10 minutes if more than 30 accounts join in a minute"],
  ["slowModeGeneral", "Slow mode in #general", "Members can send one message every 10 seconds"],
];

/** Prototype "Moderation tools": each change is saved and applied to the server at once (D11). */
export function ModerationTools() {
  const toast = useToast();
  const { data } = useDiscordModeration(true);
  const save = useSaveModeration();
  const apply = (patch: Partial<DiscordModeration>) => {
    if (!data) return;
    save.mutate({ ...data, ...patch }, { onError: (e) => toast({ kind: "err", title: "Could not change the moderation tools", body: e.message }) });
  };

  return (
    <Card>
      <CardHeader
        title="Moderation tools"
        subtitle="AutoMod and safety settings for the Clubhouse"
        action={
          <Link className="linkish" to="/community">
            Review queue <Icon name="right" size="sm" />
          </Link>
        }
      />
      <div className="g c2" style={{ gap: "0 32px" }}>
        {TOOLS.map(([key, label, description]) => (
          <div key={key} className="setrow">
            <div className="tx">
              <b>{label}</b>
              <span>{description}</span>
            </div>
            <label className="sw">
              <input type="checkbox" role="switch" aria-label={label} checked={data?.[key] ?? false} disabled={!data} onChange={(e) => apply({ [key]: e.target.checked })} />
              <span className="tr" />
            </label>
          </div>
        ))}
        <div className="setrow">
          <div className="tx">
            <b>Verification level</b>
            <span>Members need a verified email and 5 minutes on Discord</span>
          </div>
          <select
            className="sel sm"
            style={{ width: "auto" }}
            aria-label="Verification level"
            value={data?.verificationLevel ?? "medium"}
            disabled={!data}
            onChange={(e) => apply({ verificationLevel: e.target.value as DiscordModeration["verificationLevel"] })}
          >
            <option value="medium">Medium</option>
            <option value="low">Low</option>
            <option value="high">High</option>
          </select>
        </div>
      </div>
    </Card>
  );
}
