export class CsvError extends Error {
  readonly row: number;

  constructor(message: string, row: number) {
    super(`row ${row}: ${message}`);
    this.row = row;

    this.name = "CsvError";
  }
}

// Splits one line into fields. Fields may be quoted with double quotes, and a doubled quote
// inside a quoted field stands for one quote.
export function parseLine(line: string, row: number): string[] {
  const fields: string[] = [];
  let field = "";
  let inQuotes = false;
  let i = 0;
  while (i < line.length) {
    const ch = line[i];
    if (inQuotes) {
      if (ch === '"') {
        if (i + 1 < line.length && line[i + 1] === '"') {
          field += '"';
          i++;
        } else {
          inQuotes = false;
        }
      } else {
        field += ch;
      }
    } else if (ch === '"') {
      inQuotes = true;
    } else if (ch === ",") {
      fields.push(field);
      field = "";
    } else {
      field += ch;
    }
    i++;
  }
  if (inQuotes) {
    throw new CsvError("unterminated quoted field", row);
  }
  fields.push(field);
  return fields;
}

export type CsvRecord = Record<string, string | undefined>;

export function parseCsv(text: string): CsvRecord[] {
  const lines = text
    .split("\n")
    .map((line) => line.trim())
    .filter((line) => line.length > 0);
  if (lines.length === 0) {
    return [];
  }
  const header = parseLine(lines[0], 1);
  const records: CsvRecord[] = [];
  for (let i = 1; i < lines.length; i++) {
    const fields = parseLine(lines[i], i + 1);
    if (fields.length !== header.length) {
      throw new CsvError(
        `expected ${header.length} fields but found ${fields.length}`,
        i + 1,
      );
    }
    const record: CsvRecord = {};
    header.forEach((name, index) => {
      const value = fields.at(index);
      if (value === undefined) throw new CsvError("missing field", i + 1);
      record[name] = value;
    });
    records.push(record);
  }
  return records;
}
