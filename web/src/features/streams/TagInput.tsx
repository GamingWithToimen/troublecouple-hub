import { useState } from "react";
import { Icon } from "../../components/ui/Icon";

const SUGGESTIONS = ["Co-op", "Horror", "Dutch", "Viewer games", "Giveaway"];
const MAX = 10;

/** Tag chips with a typing field: Enter adds, Backspace on an empty field removes the last (prototype renderTags). */
export function TagInput({ id, tags, onChange }: { id: string; tags: string[]; onChange: (tags: string[]) => void }) {
  const [text, setText] = useState("");
  const add = (value: string) => {
    const v = value.trim().slice(0, 25);
    if (v && tags.length < MAX && !tags.some((t) => t.toLowerCase() === v.toLowerCase())) onChange([...tags, v]);
  };

  return (
    <div className="fld">
      <label htmlFor={id}>Tags</label>
      <div className="in" style={{ height: "auto", minHeight: 42, display: "flex", flexWrap: "wrap", gap: 6, padding: "7px 8px", alignItems: "center" }}>
        {tags.map((t, i) => (
          <span className="tag" key={t}>
            {t}
            <button type="button" aria-label={`Remove ${t}`} onClick={() => onChange(tags.filter((_, j) => j !== i))}>
              <Icon name="x" size="sm" />
            </button>
          </span>
        ))}
        <input
          id={id}
          value={text}
          maxLength={25}
          onChange={(e) => setText(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === "Enter") {
              e.preventDefault();
              add(text);
              setText("");
            } else if (e.key === "Backspace" && !text && tags.length) {
              onChange(tags.slice(0, -1));
            }
          }}
          style={{ border: 0, background: "none", outline: "none", flex: 1, minWidth: 90, height: 26, fontSize: 14 }}
          placeholder={tags.length ? "" : "Add a tag"}
        />
      </div>
      <span className="hint">
        Press Enter to add · up to 10 tags · suggestions:{" "}
        {SUGGESTIONS.map((t, i) => (
          <span key={t}>
            <button type="button" className="linkish" onClick={() => add(t)}>
              {t}
            </button>
            {i < SUGGESTIONS.length - 1 ? ", " : ""}
          </span>
        ))}
      </span>
    </div>
  );
}
