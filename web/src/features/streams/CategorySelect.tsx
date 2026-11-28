import { useEffect, useId, useState } from "react";
import { Icon } from "../../components/ui/Icon";
import { useCategories, type Category } from "./api";

/**
 * The Category field: a combobox that searches Twitch (through the API, cached) and shows recently used
 * categories first when empty (B8). Styled with the prototype's field and menu classes.
 */
export function CategorySelect({ value, onChange, error }: { value: Category | null; onChange: (c: Category) => void; error?: string }) {
  const id = useId();
  const [text, setText] = useState(value?.name ?? "");
  const [query, setQuery] = useState("");
  const [open, setOpen] = useState(false);
  const [active, setActive] = useState(0);

  useEffect(() => {
    const t = setTimeout(() => setQuery(text.trim() === (value?.name ?? "") ? "" : text.trim()), 250);
    return () => clearTimeout(t);
  }, [text, value]);

  const results = useCategories(query);
  const options = results.data ?? [];

  const pick = (c: Category) => {
    onChange(c);
    setText(c.name);
    setOpen(false);
  };

  return (
    <div className={error ? "fld bad" : "fld"} style={{ position: "relative" }}>
      <label htmlFor={id}>Category</label>
      <input
        id={id}
        className="in"
        role="combobox"
        aria-expanded={open}
        aria-controls={`${id}-list`}
        aria-autocomplete="list"
        aria-invalid={Boolean(error)}
        autoComplete="off"
        placeholder="Search Twitch categories"
        value={text}
        onFocus={() => setOpen(true)}
        onBlur={() => setTimeout(() => setOpen(false), 150)}
        onChange={(e) => {
          setText(e.target.value);
          setOpen(true);
          setActive(0);
        }}
        onKeyDown={(e) => {
          if (e.key === "ArrowDown") {
            e.preventDefault();
            setActive((a) => Math.min(a + 1, options.length - 1));
          } else if (e.key === "ArrowUp") {
            e.preventDefault();
            setActive((a) => Math.max(a - 1, 0));
          } else if (e.key === "Enter" && open && options[active]) {
            e.preventDefault();
            pick(options[active]);
          } else if (e.key === "Escape") {
            setOpen(false);
          }
        }}
      />
      <div id={`${id}-list`} role="listbox" aria-label="Categories" className={open && options.length ? "menu left open" : "menu left"} style={{ width: "100%", maxHeight: 260, overflowY: "auto" }}>
        {!query && options.length > 0 && <div className="mh">Recently used</div>}
        {options.map((c, i) => (
          <div
            key={c.id}
            role="option"
            aria-selected={i === active}
            className="mi"
            style={i === active ? { background: "var(--s3)" } : undefined}
            onMouseDown={(e) => {
              e.preventDefault();
              pick(c);
            }}
          >
            {c.boxArtUrl ? <img src={c.boxArtUrl} alt="" width={22} height={29} style={{ borderRadius: 4, objectFit: "cover" }} /> : <Icon name="pad" size="sm" />}
            {c.name}
          </div>
        ))}
      </div>
      <span className="msg">
        <Icon name="alert" size="sm" />
        {error}
      </span>
    </div>
  );
}
