import type { Json } from "./value.ts";

const HEX = "0123456789abcdef";

export function quote(text: string): string {
  let out = '"';
  for (const ch of text) {
    switch (ch) {
      case '"':
        out += '\\"';
        break;
      case "\\":
        out += "\\\\";
        break;
      case "\n":
        out += "\\n";
        break;
      case "\t":
        out += "\\t";
        break;
      case "\r":
        out += "\\r";
        break;
      default: {
        const code = ch.codePointAt(0) ?? 0;
        if (code < 0x20) {
          out += "\\u00" + HEX[code >> 4] + HEX[code & 15];
        } else {
          out += ch;
        }
      }
    }
  }
  return out + '"';
}

export interface PrintOptions {
  indent: number;
  sortKeys?: boolean;
  maxInlineWidth?: number;
}

export function compact(value: Json): string {
  switch (value.kind) {
    case "null":
      return "null";
    case "bool":
      return value.value ? "true" : "false";
    case "number":
      return Number.isFinite(value.value) ? String(value.value) : "null";
    case "string":
      return quote(value.value);
    case "array":
      return "[" + value.items.map(compact).join(",") + "]";
    case "object":
      return (
        "{" +
        value.fields
          .map((f) => quote(f.key) + ":" + compact(f.value))
          .join(",") +
        "}"
      );
  }
}

export function pretty(value: Json, options: PrintOptions, depth = 0): string {
  const pad = " ".repeat(options.indent * (depth + 1));
  const closing = " ".repeat(options.indent * depth);
  const inline = compact(value);
  if (
    options.maxInlineWidth !== undefined &&
    inline.length + closing.length <= options.maxInlineWidth
  ) {
    return inline.split(",").join(", ").split('":').join('": ');
  }
  switch (value.kind) {
    case "array": {
      if (value.items.length === 0) {
        return "[]";
      }
      const items = value.items.map(
        (item) => pad + pretty(item, options, depth + 1),
      );
      return "[\n" + items.join(",\n") + "\n" + closing + "]";
    }
    case "object": {
      if (value.fields.length === 0) {
        return "{}";
      }
      const fields = value.fields.slice();
      if (options.sortKeys === true) {
        fields.sort((a, b) => (a.key < b.key ? -1 : a.key > b.key ? 1 : 0));
      }
      const lines = fields.map(
        (f) => `${pad}${quote(f.key)}: ${pretty(f.value, options, depth + 1)}`,
      );
      return "{\n" + lines.join(",\n") + "\n" + closing + "}";
    }
    default:
      return inline;
  }
}
