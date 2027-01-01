// Reformats Markdown pipe tables: pads every column to its widest cell, keeps the
// alignment the delimiter row declares, and reports rows that do not fit.

type Alignment = "left" | "right" | "center" | "none";

interface Table {
  header: string[];
  alignments: Alignment[];
  rows: string[][];
  warnings: string[];
}

interface FormatOptions {
  readonly minimumWidth: number;
  readonly numericRight: boolean;
}

const DEFAULTS: FormatOptions = { minimumWidth: 3, numericRight: false };

function splitRow(line: string): string[] {
  let text = line.trim();
  if (text.startsWith("|")) {
    text = text.slice(1);
  }
  if (text.endsWith("|") && !text.endsWith("\\|")) {
    text = text.slice(0, text.length - 1);
  }
  const cells: string[] = [];
  let cell = "";
  let inCode = false;
  for (let i = 0; i < text.length; i++) {
    const ch = text[i];
    if (ch === "\\" && i + 1 < text.length && text[i + 1] === "|") {
      cell += "\\|";
      i++;
    } else if (ch === "`") {
      inCode = !inCode;
      cell += ch;
    } else if (ch === "|" && !inCode) {
      cells.push(cell.trim());
      cell = "";
    } else {
      cell += ch;
    }
  }
  cells.push(cell.trim());
  return cells;
}

function parseAlignment(cell: string): Alignment | undefined {
  const text = cell.trim();
  const left = text.startsWith(":");
  const right = text.endsWith(":");
  const dashes = text.slice(left ? 1 : 0, right ? text.length - 1 : text.length);
  if (dashes.length === 0) {
    return undefined;
  }
  for (const ch of dashes) {
    if (ch !== "-") {
      return undefined;
    }
  }
  if (left && right) {
    return "center";
  }
  if (left) {
    return "left";
  }
  return right ? "right" : "none";
}

function isTableLine(line: string): boolean {
  return line.includes("|");
}

function isDelimiterRow(line: string): boolean {
  return isTableLine(line) && splitRow(line).every((cell) => parseAlignment(cell) !== undefined);
}

function parseTable(lines: readonly string[], firstLine: number): Table {
  const header = splitRow(lines[0]);
  const alignments = splitRow(lines[1]).map((cell) => parseAlignment(cell) ?? "none");
  const warnings: string[] = [];
  if (alignments.length !== header.length) {
    warnings.push(
      "line " +
        String(firstLine + 1) +
        ": delimiter row has " +
        String(alignments.length) +
        " columns, header has " +
        String(header.length),
    );
    while (alignments.length < header.length) {
      alignments.push("none");
    }
    alignments.length = header.length;
  }
  const rows: string[][] = [];
  for (let i = 2; i < lines.length; i++) {
    const cells = splitRow(lines[i]);
    if (cells.length > header.length) {
      warnings.push(
        "line " + String(firstLine + i + 1) + ": " + String(cells.length - header.length) + " extra cell(s) dropped",
      );
      cells.length = header.length;
    } else if (cells.length < header.length) {
      warnings.push(
        "line " + String(firstLine + i + 1) + ": " + String(header.length - cells.length) + " missing cell(s) filled",
      );
      while (cells.length < header.length) {
        cells.push("");
      }
    }
    rows.push(cells);
  }
  return { header, alignments, rows, warnings };
}

function displayWidth(cell: string): number {
  // An escaped pipe shows as one character.
  return Array.from(cell.replaceAll("\\|", "|")).length;
}

function isNumeric(cell: string): boolean {
  if (cell.length === 0) {
    return false;
  }
  const text = cell.endsWith("%") ? cell.slice(0, cell.length - 1) : cell;
  return text.length > 0 && !Number.isNaN(Number(text.replaceAll(",", "")));
}

function pad(cell: string, width: number, alignment: Alignment): string {
  const space = width - displayWidth(cell);
  if (space <= 0) {
    return cell;
  }
  switch (alignment) {
    case "right":
      return " ".repeat(space) + cell;
    case "center": {
      const before = Math.floor(space / 2);
      return " ".repeat(before) + cell + " ".repeat(space - before);
    }
    default:
      return cell + " ".repeat(space);
  }
}

function delimiter(width: number, alignment: Alignment): string {
  switch (alignment) {
    case "left":
      return ":" + "-".repeat(width - 1);
    case "right":
      return "-".repeat(width - 1) + ":";
    case "center":
      return ":" + "-".repeat(width - 2) + ":";
    case "none":
      return "-".repeat(width);
  }
}

function formatTable(table: Table, options: FormatOptions): string[] {
  const alignments = table.alignments.map((alignment, column) => {
    if (alignment !== "none" || !options.numericRight || table.rows.length === 0) {
      return alignment;
    }
    return table.rows.every((row) => row[column] === "" || isNumeric(row[column])) ? "right" : alignment;
  });
  const widths = table.header.map((cell, column) => {
    let width = Math.max(options.minimumWidth, displayWidth(cell));
    for (const row of table.rows) {
      width = Math.max(width, displayWidth(row[column]));
    }
    return width;
  });
  const renderRow = (cells: readonly string[]): string =>
    "| " + cells.map((cell, column) => pad(cell, widths[column], alignments[column])).join(" | ") + " |";
  const out = [renderRow(table.header)];
  out.push("| " + widths.map((width, column) => delimiter(width, alignments[column])).join(" | ") + " |");
  for (const row of table.rows) {
    out.push(renderRow(row));
  }
  return out;
}

interface DocumentResult {
  lines: string[];
  tables: number;
  warnings: string[];
}

function formatDocument(source: string, options: FormatOptions): DocumentResult {
  const lines = source.split("\n");
  const result: DocumentResult = { lines: [], tables: 0, warnings: [] };
  let index = 0;
  let inFence = false;
  while (index < lines.length) {
    const line = lines[index];
    if (line.trim().startsWith("```")) {
      inFence = !inFence;
      result.lines.push(line);
      index++;
      continue;
    }
    const startsTable =
      !inFence && isTableLine(line) && index + 1 < lines.length && isDelimiterRow(lines[index + 1]);
    if (!startsTable) {
      result.lines.push(line);
      index++;
      continue;
    }
    let end = index + 2;
    while (end < lines.length && isTableLine(lines[end]) && lines[end].trim() !== "") {
      end++;
    }
    const table = parseTable(lines.slice(index, end), index);
    result.tables++;
    result.warnings.push(...table.warnings);
    result.lines.push(...formatTable(table, options));
    index = end;
  }
  return result;
}

const DOCUMENT = `# Release checklist

| Step | Owner | Status |
|---|:---:|---:|
| Freeze the branch | Ines | done |
| Run \`make test | tee log\` | Oskar | 2 failures |
| Tag | | pending |

Prose with a | pipe is left alone.

Item|Qty|Unit price|Share
-|-|-|-
Bolt M6|1,200|0.04|12%
Washer|800|0.015|3.5%
Bracket \\| left|16|2.5|n/a
Çelik somun|40|0.2|

\`\`\`
| not | a table |
|-----|---------|
\`\`\`

| Key | Value |
|:--|--:|:-:|
| a | 1 | surplus | more |
| b |
`;

function printResult(title: string, result: DocumentResult): void {
  console.log("== " + title);
  for (const line of result.lines) {
    console.log(line);
  }
  console.log("tables: " + String(result.tables));
  for (const warning of result.warnings) {
    console.log("warning: " + warning);
  }
}

const first = formatDocument(DOCUMENT, DEFAULTS);
printResult("default options", first);

const again = formatDocument(first.lines.join("\n"), DEFAULTS);
console.log("idempotent: " + String(again.lines.join("\n") === first.lines.join("\n")));
console.log("warnings on second pass: " + String(again.warnings.length));

const numeric = formatDocument("Item|Qty|Unit price|Share\n-|-|-|-\nBolt M6|1,200|0.04|12%\nWasher|800|0.015|3.5%", {
  minimumWidth: 5,
  numericRight: true,
});
printResult("numeric columns to the right, minimum width 5", numeric);

console.log("== cells");
console.log(splitRow("| a | b \\| c | `d | e` |").join(" ; "));
console.log(splitRow("no outer | pipes").join(" ; "));
console.log(
  [":--", "--:", ":-:", "---", ":", "-x-", ""].map((cell) => parseAlignment(cell) ?? "invalid").join(" "),
);
