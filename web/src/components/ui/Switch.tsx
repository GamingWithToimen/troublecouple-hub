import type { ReactNode } from "react";

interface SwitchProps {
  label: ReactNode;
  checked: boolean;
  onChange?: (checked: boolean) => void;
  disabled?: boolean;
}

export function Switch({ label, checked, onChange, disabled }: SwitchProps) {
  return (
    <label className="sw">
      <input type="checkbox" role="switch" checked={checked} disabled={disabled} onChange={(e) => onChange?.(e.target.checked)} />
      <span className="tr" />
      {label}
    </label>
  );
}

export function Checkbox({ label, checked, onChange }: SwitchProps) {
  return (
    <label className="row" style={{ gap: 8 }}>
      <input type="checkbox" className="chk" checked={checked} onChange={(e) => onChange?.(e.target.checked)} />
      {label}
    </label>
  );
}
