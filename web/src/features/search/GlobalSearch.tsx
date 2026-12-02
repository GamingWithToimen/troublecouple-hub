import { useId, useRef, useState, type KeyboardEvent } from "react";
import { useNavigate } from "react-router";
import { cx } from "../../components/ui/cx";
import { Icon } from "../../components/ui/Icon";
import { useGlobalSearch, type SearchResult } from "./useGlobalSearch";

/** The top bar's search: results below the field, Enter opens the highlighted (first) one. */
export function GlobalSearch() {
  const [text, setText] = useState("");
  const [open, setOpen] = useState(false);
  const [at, setAt] = useState(0);
  const field = useRef<HTMLInputElement>(null);
  const listId = useId();
  const navigate = useNavigate();
  const { q, results, answered, failed } = useGlobalSearch(text);
  const index = Math.min(at, Math.max(0, results.length - 1));
  const shown = open && q !== "" && (results.length > 0 || answered);

  const choose = (r: SearchResult) => {
    setText("");
    setOpen(false);
    field.current?.blur();
    void navigate(r.link);
  };

  const onKeyDown = (e: KeyboardEvent) => {
    if (e.key === "Escape") {
      setOpen(false);
      field.current?.blur();
    } else if (e.key === "Enter") {
      e.preventDefault();
      const r = results[index];
      if (shown && r) choose(r);
    } else if (results.length > 0 && (e.key === "ArrowDown" || e.key === "ArrowUp")) {
      e.preventDefault();
      setAt((index + (e.key === "ArrowDown" ? 1 : results.length - 1)) % results.length);
    }
  };

  return (
    <div className="search mw">
      <Icon name="search" />
      <input
        ref={field}
        type="search"
        data-global-search
        maxLength={100}
        placeholder="Search streams, clips, members…"
        autoComplete="off"
        role="combobox"
        aria-label="Search"
        aria-expanded={shown}
        aria-controls={listId}
        aria-autocomplete="list"
        aria-activedescendant={shown && results.length > 0 ? `${listId}-${index}` : undefined}
        value={text}
        onChange={(e) => {
          setText(e.target.value);
          setAt(0);
          setOpen(true);
        }}
        onFocus={() => setOpen(true)}
        onBlur={() => setOpen(false)}
        onKeyDown={onKeyDown}
      />
      <span className="kbd">/</span>
      {shown && (
        // Keeping the focus in the field lets a click on a result land before the list closes.
        <div className="menu open" style={{ width: "min(400px,90cqw)" }} onMouseDown={(e) => e.preventDefault()}>
          {results.length > 0 ? (
            <>
              <div className="mh">Results for &quot;{q}&quot;</div>
              <div id={listId} role="listbox" aria-label="Search results">
                {results.map((r, i) => (
                  <div
                    key={r.link}
                    id={`${listId}-${i}`}
                    role="option"
                    aria-selected={i === index}
                    className={cx("mi", i === index && "hl")}
                    style={{ cursor: "pointer" }}
                    onClick={() => choose(r)}
                  >
                    <Icon name={r.icon} />
                    <span style={{ overflow: "hidden", textOverflow: "ellipsis", whiteSpace: "nowrap" }}>{r.label}</span>
                    <small className="nw">{r.sub}</small>
                  </div>
                ))}
              </div>
            </>
          ) : (
            <div className="empty" style={{ padding: "24px 12px" }} role="status">
              <h4 style={{ fontSize: 15 }}>{failed ? "Search is not available right now" : `Nothing found for "${q}"`}</h4>
              <p style={{ fontSize: 13 }}>{failed ? "Try again in a moment." : "Try a game, a stream title or a member name."}</p>
            </div>
          )}
        </div>
      )}
    </div>
  );
}
