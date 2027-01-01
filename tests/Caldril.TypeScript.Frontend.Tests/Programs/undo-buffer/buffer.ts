export interface Position {
  readonly line: number;
  readonly column: number;
}

export interface Range {
  readonly start: Position;
  readonly end: Position;
}

export function position(line: number, column: number): Position {
  return { line, column };
}

export function before(a: Position, b: Position): boolean {
  return a.line < b.line || (a.line === b.line && a.column < b.column);
}

export function show(p: Position): string {
  return String(p.line + 1) + ":" + String(p.column + 1);
}

// A text buffer as an array of lines. Lines and columns count from zero.
export class TextBuffer {
  private lines: string[];
  revision = 0;

  constructor(text: string) {
    this.lines = text.split("\n");
  }

  get lineCount(): number {
    return this.lines.length;
  }

  line(index: number): string {
    if (index < 0 || index >= this.lines.length) {
      throw new RangeError("line " + String(index + 1) + " does not exist");
    }
    return this.lines[index];
  }

  text(): string {
    return this.lines.join("\n");
  }

  end(): Position {
    return { line: this.lines.length - 1, column: this.lines[this.lines.length - 1].length };
  }

  clamp(p: Position): Position {
    const line = Math.min(Math.max(p.line, 0), this.lines.length - 1);
    const column = Math.min(Math.max(p.column, 0), this.lines[line].length);
    return { line, column };
  }

  private check(p: Position): void {
    if (p.line < 0 || p.line >= this.lines.length || p.column < 0 || p.column > this.lines[p.line].length) {
      throw new RangeError("position " + show(p) + " is outside the buffer");
    }
  }

  // Inserts text and returns the position just after it.
  insert(at: Position, text: string): Position {
    this.check(at);
    const current = this.lines[at.line];
    const head = current.slice(0, at.column);
    const tail = current.slice(at.column);
    const pieces = text.split("\n");
    this.revision++;
    if (pieces.length === 1) {
      this.lines[at.line] = head + text + tail;
      return { line: at.line, column: at.column + text.length };
    }
    const last = pieces[pieces.length - 1];
    const inserted = [head + pieces[0], ...pieces.slice(1, pieces.length - 1), last + tail];
    this.lines.splice(at.line, 1, ...inserted);
    return { line: at.line + pieces.length - 1, column: last.length };
  }

  // Removes the range and returns the removed text.
  remove(range: Range): string {
    this.check(range.start);
    this.check(range.end);
    if (before(range.end, range.start)) {
      throw new RangeError("range ends before it starts");
    }
    const removed = this.slice(range);
    const head = this.lines[range.start.line].slice(0, range.start.column);
    const tail = this.lines[range.end.line].slice(range.end.column);
    this.lines.splice(range.start.line, range.end.line - range.start.line + 1, head + tail);
    this.revision++;
    return removed;
  }

  slice(range: Range): string {
    if (range.start.line === range.end.line) {
      return this.lines[range.start.line].slice(range.start.column, range.end.column);
    }
    const parts = [this.lines[range.start.line].slice(range.start.column)];
    for (let i = range.start.line + 1; i < range.end.line; i++) {
      parts.push(this.lines[i]);
    }
    parts.push(this.lines[range.end.line].slice(0, range.end.column));
    return parts.join("\n");
  }

  find(needle: string, from: Position): Position | undefined {
    for (let i = from.line; i < this.lines.length; i++) {
      const column = this.lines[i].indexOf(needle, i === from.line ? from.column : 0);
      if (column >= 0) {
        return { line: i, column };
      }
    }
    return undefined;
  }

  wordCount(): number {
    let count = 0;
    for (const line of this.lines) {
      count += line.split(" ").filter((word) => word !== "").length;
    }
    return count;
  }
}
