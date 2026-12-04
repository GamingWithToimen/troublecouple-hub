interface Tab<T extends string> {
  value: T;
  label: string;
  count?: number;
}

export function Tabs<T extends string>({ value, tabs, onChange }: { value: T; tabs: Tab<T>[]; onChange: (value: T) => void }) {
  return (
    <div className="tabs" role="tablist">
      {tabs.map((t) => (
        <button key={t.value} type="button" role="tab" className={t.value === value ? "on" : undefined} aria-selected={t.value === value} onClick={() => onChange(t.value)}>
          {t.label}
          {/* Read as "Upcoming, 6": the visible text names the tab, so no aria-label that differs from it (axe). */}
          {t.count !== undefined && <span className="sr">, </span>}
          {t.count !== undefined && <span className="ct">{t.count}</span>}
        </button>
      ))}
    </div>
  );
}
