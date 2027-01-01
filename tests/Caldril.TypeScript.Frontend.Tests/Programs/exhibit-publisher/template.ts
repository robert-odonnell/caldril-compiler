type Part =
  | { kind: "literal"; text: string }
  | { kind: "field"; key: string; fallback: string };

export type Render = (fields: Map<string, string>) => string;

export function compile(source: string): Render {
  const parts: Part[] = [];
  let cursor = 0;
  while (cursor < source.length) {
    const open = source.indexOf("{{", cursor);
    if (open < 0) {
      parts.push({ kind: "literal", text: source.slice(cursor) });
      break;
    }
    if (open > cursor) {
      parts.push({ kind: "literal", text: source.slice(cursor, open) });
    }
    const close = source.indexOf("}}", open + 2);
    if (close < 0) {
      throw new Error(`unclosed placeholder at ${open}`);
    }
    const spec = source.slice(open + 2, close);
    const bar = spec.indexOf("|");
    const key = (bar < 0 ? spec : spec.slice(0, bar)).trim();
    if (key.length === 0) {
      throw new Error(`empty field at ${open}`);
    }
    const fallback = bar < 0 ? "" : spec.slice(bar + 1).trim();
    parts.push({ kind: "field", key, fallback });
    cursor = close + 2;
  }

  return (fields) => {
    const chunks: string[] = [];
    for (const part of parts) {
      switch (part.kind) {
        case "literal":
          chunks.push(part.text);
          break;
        case "field":
          chunks.push(fields.get(part.key) ?? part.fallback);
          break;
      }
    }
    return chunks.join("");
  };
}
