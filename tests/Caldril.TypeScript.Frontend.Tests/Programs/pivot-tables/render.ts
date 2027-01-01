import type { Pivot } from "./aggregate.ts";
import type { Column } from "./columns.ts";
import type { DataFrame } from "./frame.ts";

// A number with a fixed count of decimals and commas between thousands.
export function formatNumber(value: number, decimals: number): string {
  const fixed = Math.abs(value).toFixed(decimals);
  const point = fixed.indexOf(".");
  const whole = point < 0 ? fixed : fixed.slice(0, point);
  const fraction = point < 0 ? "" : fixed.slice(point);
  const groups: string[] = [];
  for (let end = whole.length; end > 0; end -= 3) {
    groups.unshift(whole.slice(Math.max(0, end - 3), end));
  }
  const text = `${groups.join(",")}${fraction}`;
  return value < 0 && [...text].some((symbol) => symbol >= "1" && symbol <= "9") ? `-${text}` : text;
}

export type Alignment = "left" | "right";

// Lays out a header and rows of text in padded columns, with a rule under the header.
export function renderTable(header: ReadonlyArray<string>, rows: ReadonlyArray<ReadonlyArray<string>>, alignments: ReadonlyArray<Alignment>): string[] {
  const widths = header.map((title, column) => Math.max(title.length, ...rows.map((row) => row[column].length)));
  const layout = (cells: ReadonlyArray<string>): string =>
    cells
      .map((cell, column) => (alignments[column] === "right" ? cell.padStart(widths[column]) : cell.padEnd(widths[column])))
      .join("  ")
      .trimEnd();
  return [layout(header), widths.map((width) => "-".repeat(width)).join("  "), ...rows.map(layout)];
}

// The cells of a column as text: numbers with the given decimals (none for whole numbers by
// default, two otherwise), booleans as yes and no.
function columnTexts(column: Column, decimals: number | undefined): string[] {
  switch (column.kind) {
    case "number": {
      const places = decimals ?? (column.values.every((value) => Number.isInteger(value)) ? 0 : 2);
      return column.values.map((value) => formatNumber(value, places));
    }
    case "string":
      return [...column.values];
    case "boolean":
      return column.values.map((value) => (value ? "yes" : "no"));
    default: {
      const unreachable: never = column;
      return unreachable;
    }
  }
}

export function renderFrame(frame: DataFrame, decimals: Record<string, number | undefined> = {}): string[] {
  const texts = frame.columns.map((column) => columnTexts(column, decimals[column.name]));
  const rows: string[][] = [];
  for (let row = 0; row < frame.rowCount; row++) {
    rows.push(texts.map((column) => column[row]));
  }
  const alignments = frame.columns.map((column): Alignment => (column.kind === "number" ? "right" : "left"));
  return renderTable(frame.names, rows, alignments);
}

export function renderPivot(pivot: Pivot, decimals: number): string[] {
  const show = (value: number | undefined): string => (value === undefined ? "-" : formatNumber(value, decimals));
  const rows = pivot.rowLabels.map((label, row) => [label, ...pivot.cells[row].map(show), show(pivot.rowTotals[row])]);
  rows.push(["all", ...pivot.columnTotals.map(show), show(pivot.grandTotal)]);
  const header = ["", ...pivot.columnLabels, "all"];
  return renderTable(header, rows, header.map((_, column): Alignment => (column === 0 ? "left" : "right")));
}
