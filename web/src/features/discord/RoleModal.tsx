import { useState } from "react";
import { Alert } from "../../components/ui/Alert";
import { Button } from "../../components/ui/Button";
import { Icon } from "../../components/ui/Icon";
import { Modal } from "../../components/ui/Modal";
import { Switch } from "../../components/ui/Switch";
import { ApiError } from "../../lib/api/client";
import { useDeleteRole, useSaveRole, type DiscordRole, type DiscordRoleInput } from "./api";

/** Discord's own preset role colors. */
const SWATCHES = ["#99aab5", "#1abc9c", "#2ecc71", "#3498db", "#9b59b6", "#e91e63", "#f1c40f", "#e67e22", "#e74c3c", "#95a5a6"];
const HEX = /^#[0-9a-f]{6}$/i;

interface RoleModalProps {
  role: DiscordRole | null;
  onClose: () => void;
  onDone: (title: string, body?: string) => void;
}

/** Create or edit a Discord role: name, color, hoist and mentionable. The hub never grants permissions. */
export function RoleModal({ role, onClose, onDone }: RoleModalProps) {
  const [form, setForm] = useState<DiscordRoleInput>({
    name: role?.name ?? "",
    color: role?.color ?? "#99aab5",
    hoist: role?.hoist ?? false,
    mentionable: role?.mentionable ?? false,
  });
  const [local, setLocal] = useState<Record<string, string>>({});
  const [confirmDelete, setConfirmDelete] = useState(false);
  const save = useSaveRole();
  const remove = useDeleteRole();
  const server = save.error instanceof ApiError ? (save.error.errors ?? {}) : {};
  const errors: Record<string, string | undefined> = { name: server.name?.[0], color: server.color?.[0], ...local };
  const failed = [save.error, remove.error].find((e): e is ApiError => e instanceof ApiError && !e.errors);
  const set = <K extends keyof DiscordRoleInput>(key: K, value: DiscordRoleInput[K]) => {
    setForm((f) => ({ ...f, [key]: value }));
    setLocal((l) => Object.fromEntries(Object.entries(l).filter(([k]) => k !== key)));
  };

  const submit = () => {
    const problems: Record<string, string> = {};
    if (!form.name.trim()) problems.name = "Give the role a name";
    if (!HEX.test(form.color.trim())) problems.color = "Pick a color like #99aab5";
    setLocal(problems);
    if (Object.keys(problems).length) return;
    const input = { ...form, name: form.name.trim(), color: form.color.trim().toLowerCase() };
    save.mutate(
      { id: role?.id ?? null, input },
      { onSuccess: (r) => (role ? onDone("Role saved", r.name) : onDone("Role created", `${r.name} is now on the Discord server.`)) },
    );
  };

  return (
    <Modal
      title={role ? "Edit role" : "New role"}
      description="Changes go to Discord at once. New roles get no permissions; give those in Discord."
      width="narrow"
      onClose={onClose}
      footer={
        <>
          {role && (
            <Button
              variant="danger"
              icon="trash"
              className="left"
              loading={remove.isPending}
              onClick={() => {
                if (!confirmDelete) {
                  setConfirmDelete(true);
                  return;
                }
                remove.mutate(role.id, { onSuccess: () => onDone("Role deleted", role.name) });
              }}
            >
              {confirmDelete ? "Click again to delete" : "Delete"}
            </Button>
          )}
          <Button variant="ghost" onClick={onClose}>
            Cancel
          </Button>
          <Button variant="primary" loading={save.isPending} onClick={submit}>
            {role ? "Save role" : "Create role"}
          </Button>
        </>
      }
    >
      <div className="frm" data-added="">
        {failed && (
          <Alert tone="error" title={failed.title}>
            {failed.detail ?? "Nothing was changed on Discord."}
          </Alert>
        )}
        <div className={errors.name ? "fld bad" : "fld"}>
          <label htmlFor="rm-name">Name</label>
          <input className="in" id="rm-name" maxLength={100} value={form.name} placeholder="e.g. Lethal crew" aria-invalid={Boolean(errors.name)} onChange={(e) => set("name", e.target.value)} />
          <span className="msg">
            <Icon name="alert" size="sm" />
            {errors.name}
          </span>
        </div>
        <div className={errors.color ? "fld bad" : "fld"}>
          <label htmlFor="rm-color">Color</label>
          <div className="row" style={{ gap: 6 }} role="radiogroup" aria-label="Preset colors">
            {SWATCHES.map((c) => (
              <button
                key={c}
                type="button"
                role="radio"
                value={c}
                aria-checked={form.color.toLowerCase() === c}
                aria-label={c}
                onClick={() => set("color", c)}
                style={{ width: 26, height: 26, borderRadius: 8, background: c, border: form.color.toLowerCase() === c ? "2px solid var(--ink)" : "2px solid transparent", cursor: "pointer" }}
              />
            ))}
          </div>
          <div className="row" style={{ gap: 8, flexWrap: "nowrap" }}>
            <i aria-hidden="true" style={{ width: 20, height: 20, flex: "none", borderRadius: "50%", background: HEX.test(form.color) ? form.color : "transparent", border: "1px solid var(--line2)" }} />
            <input className="in" id="rm-color" maxLength={7} value={form.color} aria-invalid={Boolean(errors.color)} onChange={(e) => set("color", e.target.value)} />
          </div>
          <span className="msg">
            <Icon name="alert" size="sm" />
            {errors.color}
          </span>
        </div>
        <Switch label="Show separately in the member list" checked={form.hoist} onChange={(v) => set("hoist", v)} />
        <Switch label="Anyone can @mention this role" checked={form.mentionable} onChange={(v) => set("mentionable", v)} />
      </div>
    </Modal>
  );
}
