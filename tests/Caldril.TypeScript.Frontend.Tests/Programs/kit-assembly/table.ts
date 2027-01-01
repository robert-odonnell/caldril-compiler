export type Align = "left" | "right" | "center";

export interface Column<Row> {
  title: string;
  align?: Align;
  maxWidth?: number;
  value: (row: Row) => string;
}

function pad(text: string, width: number, align: Align): string {
  const gap = width - text.length;
  if (gap <= 0) {
    return text;
  }
  switch (align) {
    case "left":
      return text + " ".repeat(gap);
    case "right":
      return " ".repeat(gap) + text;
    case "center": {
      const left = Math.floor(gap / 2);
      return " ".repeat(left) + text + " ".repeat(gap - left);
    }
  }
}

// Breaks text into lines of at most `width` characters at spaces; a word longer than the width
// is split.
export function wrap(text: string, width: number): string[] {
  const lines: string[] = [];
  let line = "";
  for (const word of text.split(" ")) {
    let rest = word;
    while (rest.length > width) {
      if (line.length > 0) {
        lines.push(line);
        line = "";
      }
      lines.push(rest.slice(0, width));
      rest = rest.slice(width);
    }
    if (line.length === 0) {
      line = rest;
    } else if (line.length + 1 + rest.length <= width) {
      line += " " + rest;
    } else {
      lines.push(line);
      line = rest;
    }
  }
  if (line.length > 0 || lines.length === 0) {
    lines.push(line);
  }
  return lines;
}

export class Table<Row> {
  private readonly rows: Row[] = [];

  private readonly columns: Column<Row>[];

  constructor(columns: Column<Row>[]) {
    this.columns = columns;
  }

  add(row: Row): this {
    this.rows.push(row);
    return this;
  }

  render(): string {
    const cells: string[][][] = this.rows.map((row) =>
      this.columns.map((column) => {
        const text = column.value(row);
        return column.maxWidth === undefined
          ? [text]
          : wrap(text, column.maxWidth);
      }),
    );
    const widths = this.columns.map((column, c) => {
      let width = column.title.length;
      for (const rowCells of cells) {
        for (const line of rowCells[c]) {
          width = Math.max(width, line.length);
        }
      }
      return width;
    });
    const border = (left: string, mid: string, right: string): string =>
      left + widths.map((w) => "─".repeat(w + 2)).join(mid) + right;

    const out: string[] = [];
    out.push(border("┌", "┬", "┐"));
    out.push(
      "│" +
        this.columns
          .map(
            (column, c) => " " + pad(column.title, widths[c], "center") + " ",
          )
          .join("│") +
        "│",
    );
    out.push(border("├", "┼", "┤"));
    for (const rowCells of cells) {
      const height = Math.max(...rowCells.map((lines) => lines.length));
      for (let i = 0; i < height; i++) {
        const parts = this.columns.map((column, c) => {
          const line = i < rowCells[c].length ? rowCells[c][i] : "";
          return " " + pad(line, widths[c], column.align ?? "left") + " ";
        });
        out.push("│" + parts.join("│") + "│");
      }
    }
    out.push(border("└", "┴", "┘"));
    return out.join("\n");
  }
}
