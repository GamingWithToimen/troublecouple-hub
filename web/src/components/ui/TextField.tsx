import { useId, type InputHTMLAttributes, type ReactNode, type SelectHTMLAttributes } from "react";
import { cx } from "./cx";
import { Icon, type IconName } from "./Icon";

interface FieldShellProps {
  label: ReactNode;
  hint?: ReactNode;
  error?: string;
  id: string;
  children: ReactNode;
}

/** Label above, hint or error below. The error replaces the hint and never relies on colour alone. */
function FieldShell({ label, hint, error, id, children }: FieldShellProps) {
  return (
    <div className={cx("fld", error && "bad")}>
      <label htmlFor={id}>{label}</label>
      {children}
      {error ? (
        <span className="msg" id={`${id}-msg`}>
          <Icon name="alert" size="sm" />
          {error}
        </span>
      ) : (
        hint && (
          <span className="hint" id={`${id}-hint`}>
            {hint}
          </span>
        )
      )}
    </div>
  );
}

type TextFieldProps = InputHTMLAttributes<HTMLInputElement> & { label: ReactNode; hint?: ReactNode; error?: string; icon?: IconName };

export function TextField({ label, hint, error, icon, id: idProp, className, ...rest }: TextFieldProps) {
  const generated = useId();
  const id = idProp ?? generated;
  const describedBy = error ? `${id}-msg` : hint ? `${id}-hint` : undefined;
  const input = <input id={id} className={cx("in", className)} aria-invalid={Boolean(error)} aria-describedby={describedBy} {...rest} />;
  return (
    <FieldShell label={label} hint={hint} error={error} id={id}>
      {icon ? (
        <div className="withicon">
          <Icon name={icon} />
          {input}
        </div>
      ) : (
        input
      )}
    </FieldShell>
  );
}

type SelectProps = SelectHTMLAttributes<HTMLSelectElement> & { label: ReactNode; hint?: ReactNode; error?: string; options: (string | [string, string])[] };

export function Select({ label, hint, error, options, id: idProp, className, ...rest }: SelectProps) {
  const generated = useId();
  const id = idProp ?? generated;
  return (
    <FieldShell label={label} hint={hint} error={error} id={id}>
      <select id={id} className={cx("sel", className)} aria-invalid={Boolean(error)} aria-describedby={error ? `${id}-msg` : hint ? `${id}-hint` : undefined} {...rest}>
        {options.map((o) => {
          const [value, text] = typeof o === "string" ? [o, o] : o;
          return (
            <option key={value} value={value}>
              {text}
            </option>
          );
        })}
      </select>
    </FieldShell>
  );
}
