export type CsvRecord = Record<string, string | undefined>;
type State = "start" | "plain" | "quoted" | "afterQuote";
interface CsvRow {
  start: number;
  fields: string[];
}
export class CsvError extends Error {
  constructor(line: number, reason: string) {
    super(`line ${line}: ${reason}`);
  }
}
// Preserve newlines inside quoted fields and track the physical line where each record starts.
function rows(source: string): CsvRow[] {
  const result: CsvRow[] = [];
  let fields: string[] = [],
    value = "",
    state: State = "start",
    line = 1,
    start = 1;
  const field = (): void => {
    fields.push(value);
    value = "";
  };
  const row = (): void => {
    field();
    result.push({ start, fields });
    fields = [];
    start = line + 1;
  };
  for (let i = 0; i < source.length; i++) {
    let ch = source[i];
    if (ch === "\r" && source.at(i + 1) === "\n") {
      ch = "\n";
      i++;
    }
    if (state === "quoted") {
      if (ch === '"') state = "afterQuote";
      else value += ch;
    } else if (state === "afterQuote" && ch === '"') {
      value += '"';
      state = "quoted";
    } else if (ch === ",") {
      field();
      state = "start";
    } else if (ch === "\n") {
      row();
      state = "start";
    } else if (state === "afterQuote")
      throw new CsvError(line, "text after closing quote");
    else if (ch === '"') {
      if (state !== "start") throw new CsvError(line, "quote inside field");
      state = "quoted";
    } else {
      value += ch;
      state = "plain";
    }
    if (ch === "\n") line++;
  }
  if (state === "quoted") throw new CsvError(start, "unclosed quote");
  if (state !== "start" || fields.length > 0) row();
  return result;
}
export function parseCsv(source: string): CsvRecord[] {
  const input = rows(source);
  if (input.length === 0) return [];
  const header = input[0].fields;
  if (header.some((h) => h === "") || new Set(header).size !== header.length)
    throw new CsvError(1, "invalid column names");
  return input.slice(1).map((record) => {
    if (record.fields.length !== header.length)
      throw new CsvError(record.start, `expected ${header.length} columns`);
    const result: CsvRecord = {};
    for (const [column, name] of header.entries())
      result[name] = record.fields[column];
    return result;
  });
}
