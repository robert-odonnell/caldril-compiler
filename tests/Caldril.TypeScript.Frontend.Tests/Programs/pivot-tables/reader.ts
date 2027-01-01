import { RowFormatError } from "./columns.ts";
import type { Column } from "./columns.ts";
import { DataFrame } from "./frame.ts";

type Builder =
  | { readonly kind: "number"; readonly name: string; readonly values: number[] }
  | { readonly kind: "string"; readonly name: string; readonly values: string[] }
  | { readonly kind: "boolean"; readonly name: string; readonly values: boolean[] };

function builderFor(header: string, line: number): Builder {
  const [name, kind] = header.includes(":") ? header.split(":") : [header, "string"];
  switch (kind) {
    case "number":
      return { kind, name, values: [] };
    case "string":
      return { kind, name, values: [] };
    case "boolean":
      return { kind, name, values: [] };
    default:
      throw new RowFormatError(line, `column "${name}" has the unknown type "${kind}"`);
  }
}

// A plain decimal number: an optional minus sign, digits, and at most one point among them.
function isDecimal(text: string): boolean {
  const body = text.startsWith("-") ? text.slice(1) : text;
  const digits = [...body].filter((symbol) => symbol >= "0" && symbol <= "9").length;
  const points = [...body].filter((symbol) => symbol === ".").length;
  return digits > 0 && points <= 1 && digits + points === body.length;
}

function append(builder: Builder, text: string, line: number): void {
  switch (builder.kind) {
    case "number":
      if (!isDecimal(text)) {
        throw new RowFormatError(line, `"${text}" in column "${builder.name}" is not a number`);
      }
      builder.values.push(Number(text));
      break;
    case "string":
      builder.values.push(text);
      break;
    case "boolean":
      if (text !== "true" && text !== "false") {
        throw new RowFormatError(line, `"${text}" in column "${builder.name}" is neither true nor false`);
      }
      builder.values.push(text === "true");
      break;
    default: {
      const unreachable: never = builder;
      return unreachable;
    }
  }
}

// Reads comma-separated text. The first line names the columns, each optionally followed by a colon
// and its type (number, boolean or string, the default); blank lines are skipped.
export function readTable(text: string): DataFrame {
  const builders: Builder[] = [];
  text.split("\n").forEach((raw, index) => {
    const line = index + 1;
    if (raw.trim() === "") {
      return;
    }
    const fields = raw.split(",").map((field) => field.trim());
    if (builders.length === 0) {
      builders.push(...fields.map((header) => builderFor(header, line)));
      return;
    }
    if (fields.length !== builders.length) {
      throw new RowFormatError(line, `${fields.length} fields where the header has ${builders.length}`);
    }
    fields.forEach((field, column) => append(builders[column], field, line));
  });
  const columns: Column[] = [...builders];
  return new DataFrame(columns);
}
