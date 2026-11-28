interface StepperProps {
  label: string;
  value: number;
  min: number;
  max: number;
  onChange: (value: number) => void;
}

export function Stepper({ label, value, min, max, onChange }: StepperProps) {
  return (
    <div className="fld">
      <span className="lbl">{label}</span>
      <div className="stepper">
        <button type="button" aria-label="Fewer" onClick={() => onChange(Math.max(min, value - 1))}>
          −
        </button>
        <output role="status" aria-label={label}>
          {value}
        </output>
        <button type="button" aria-label="More" onClick={() => onChange(Math.min(max, value + 1))}>
          +
        </button>
      </div>
    </div>
  );
}
