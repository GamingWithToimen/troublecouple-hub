// The go-live template rules (database.md §5), the same as the server's DiscordTemplate, so the form can show
// errors and the preview while typing.

export const VARIABLES = ["streamer", "title", "game", "role", "link"] as const;
export const MAX_LENGTH = 2000;

const VARIABLE = /\{([A-Za-z_]+)\}/g;

const list = (names: readonly string[]) => {
  const v = names.map((n) => `{${n}}`);
  return v.length === 1 ? (v[0] ?? "") : `${v.slice(0, -1).join(", ")} or ${v[v.length - 1] ?? ""}`;
};

/** The first problem with a template, as the sentence shown under the field; null when it is fine. */
export function templateError(template: string, variables: readonly string[] = VARIABLES): string | null {
  if (!template.trim()) return "Write a message first";
  if (template.length > MAX_LENGTH) return "Keep it under 2,000 characters";
  for (const [, name = ""] of template.matchAll(VARIABLE)) {
    if (!variables.includes(name)) return `Unknown variable {${name}}. Use ${list(variables)}.`;
  }
  return null;
}

export type PreviewPart = { kind: "text" | "mention" | "bold"; text: string };

/** Fills the template like TC Bot will, keeping the mention and **bold** apart so the preview can style them. */
export function previewParts(template: string, values: Record<(typeof VARIABLES)[number], string>): PreviewPart[] {
  const parts: PreviewPart[] = [];
  const push = (kind: PreviewPart["kind"], text: string) => {
    if (!text) return;
    const last = parts[parts.length - 1];
    if (last && last.kind === kind && kind === "text") last.text += text;
    else parts.push({ kind, text });
  };
  const fill = (s: string) => s.replace(VARIABLE, (whole, name: string) => (name !== "role" && name in values ? values[name as keyof typeof values] : whole));
  for (const [i, bold] of template.split(/\*\*(.+?)\*\*/).entries()) {
    if (i % 2 === 1) {
      push("bold", fill(bold).replaceAll("{role}", values.role));
      continue;
    }
    for (const [j, piece] of bold.split("{role}").entries()) {
      if (j > 0 && values.role) push("mention", values.role);
      push("text", fill(piece));
    }
  }
  return parts;
}

/** Inserts text over the selection and returns the new value and caret (prototype: variables go in at the caret). */
export function insertAtCaret(value: string, start: number, end: number, text: string) {
  return { value: value.slice(0, start) + text + value.slice(end), caret: start + text.length };
}
