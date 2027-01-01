import type { Value } from "./value.ts";

// A small document algebra in the style of Wadler's pretty printer: a group is laid
// out flat when it fits in the remaining width and broken at its lines otherwise.
export type Doc =
  | { readonly kind: "text"; readonly text: string }
  | { readonly kind: "line"; readonly flat: string }
  | { readonly kind: "concat"; readonly parts: readonly Doc[] }
  | { readonly kind: "nest"; readonly indent: number; readonly body: Doc }
  | { readonly kind: "group"; readonly body: Doc };

export const text = (value: string): Doc => ({ kind: "text", text: value });
export const line: Doc = { kind: "line", flat: " " };
export const softline: Doc = { kind: "line", flat: "" };
export const concat = (...parts: Doc[]): Doc => ({ kind: "concat", parts });
export const nest = (indent: number, body: Doc): Doc => ({ kind: "nest", indent, body });
export const group = (body: Doc): Doc => ({ kind: "group", body });

export function join(separator: Doc, docs: readonly Doc[]): Doc {
  const parts: Doc[] = [];
  docs.forEach((doc, index) => {
    if (index > 0) {
      parts.push(separator);
    }
    parts.push(doc);
  });
  return { kind: "concat", parts };
}

function flatWidth(doc: Doc): number {
  switch (doc.kind) {
    case "text":
      return doc.text.length;
    case "line":
      return doc.flat.length;
    case "concat":
      return doc.parts.reduce((total, part) => total + flatWidth(part), 0);
    case "nest":
    case "group":
      return flatWidth(doc.body);
  }
}

interface Frame {
  readonly indent: number;
  readonly flat: boolean;
  readonly doc: Doc;
}

export function render(doc: Doc, width: number): string {
  const out: string[] = [];
  let current = "";
  const work: Frame[] = [{ indent: 0, flat: false, doc }];
  while (work.length > 0) {
    const frame = work[work.length - 1];
    work.length = work.length - 1;
    const item = frame.doc;
    switch (item.kind) {
      case "text":
        current += item.text;
        break;
      case "line":
        if (frame.flat) {
          current += item.flat;
        } else {
          out.push(current);
          current = " ".repeat(frame.indent);
        }
        break;
      case "concat":
        for (let i = item.parts.length - 1; i >= 0; i--) {
          work.push({ indent: frame.indent, flat: frame.flat, doc: item.parts[i] });
        }
        break;
      case "nest":
        work.push({ indent: frame.indent + item.indent, flat: frame.flat, doc: item.body });
        break;
      case "group": {
        const fits = frame.flat || current.length + flatWidth(item.body) <= width;
        work.push({ indent: frame.indent, flat: fits, doc: item.body });
        break;
      }
    }
  }
  out.push(current);
  return out.join("\n");
}

function quote(value: string): string {
  let out = '"';
  for (const ch of value) {
    if (ch === '"' || ch === "\\") {
      out += "\\" + ch;
    } else if (ch === "\n") {
      out += "\\n";
    } else if (ch === "\t") {
      out += "\\t";
    } else {
      out += ch;
    }
  }
  return out + '"';
}

function isBareKey(key: string): boolean {
  if (key.length === 0 || (key[0] >= "0" && key[0] <= "9")) {
    return false;
  }
  for (const ch of key) {
    if (!((ch >= "a" && ch <= "z") || (ch >= "A" && ch <= "Z") || ch === "_" || (ch >= "0" && ch <= "9"))) {
      return false;
    }
  }
  return true;
}

export interface Style {
  readonly indent: number;
  readonly bareKeys: boolean;
  readonly sortKeys: boolean;
}

export function toDoc(value: Value, style: Style): Doc {
  switch (value.kind) {
    case "null":
      return text("null");
    case "boolean":
      return text(value.value ? "true" : "false");
    case "number":
      return text(String(value.value));
    case "string":
      return text(quote(value.value));
    case "array": {
      if (value.items.length === 0) {
        return text("[]");
      }
      const items = value.items.map((item) => toDoc(item, style));
      return group(
        concat(text("["), nest(style.indent, concat(softline, join(concat(text(","), line), items))), softline, text("]")),
      );
    }
    case "object": {
      if (value.members.length === 0) {
        return text("{}");
      }
      const members = style.sortKeys
        ? [...value.members].sort((a, b) => (a.key < b.key ? -1 : a.key > b.key ? 1 : 0))
        : value.members;
      const docs = members.map((member) =>
        concat(
          text(style.bareKeys && isBareKey(member.key) ? member.key : quote(member.key)),
          text(": "),
          toDoc(member.value, style),
        ),
      );
      return group(
        concat(text("{"), nest(style.indent, concat(line, join(concat(text(","), line), docs))), line, text("}")),
      );
    }
  }
}
