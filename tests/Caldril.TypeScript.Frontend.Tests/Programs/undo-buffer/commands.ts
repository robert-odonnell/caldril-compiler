import { show } from "./buffer.ts";
import type { Position, Range, TextBuffer } from "./buffer.ts";

// A command changes the buffer and knows how to take the change back.
export interface Command {
  readonly label: string;
  apply(buffer: TextBuffer): Position;
  revert(buffer: TextBuffer): Position;
  // A command may absorb the one that follows it, so typing undoes word by word.
  merge?(next: Command): Command | undefined;
}

export class InsertCommand implements Command {
  readonly label: string;
  readonly at: Position;
  readonly text: string;
  private end: Position;

  constructor(at: Position, text: string) {
    this.at = at;
    this.text = text;
    this.end = at;
    this.label = "insert " + quoted(this.text) + " at " + show(this.at);
  }

  apply(buffer: TextBuffer): Position {
    this.end = buffer.insert(this.at, this.text);
    return this.end;
  }

  revert(buffer: TextBuffer): Position {
    buffer.remove({ start: this.at, end: this.end });
    return this.at;
  }

  merge(next: Command): Command | undefined {
    if (!(next instanceof InsertCommand)) {
      return undefined;
    }
    const adjacent = next.at.line === this.end.line && next.at.column === this.end.column;
    const breaksWord = this.text.endsWith(" ") || next.text.includes("\n") || this.text.includes("\n");
    if (!adjacent || breaksWord) {
      return undefined;
    }
    const merged = new InsertCommand(this.at, this.text + next.text);
    merged.end = next.end;
    return merged;
  }
}

export class DeleteCommand implements Command {
  readonly merge = undefined;
  readonly label: string;
  readonly range: Range;
  private removed = "";

  constructor(range: Range) {
    this.range = range;
    this.label = "delete " + show(this.range.start) + "-" + show(this.range.end);
  }

  apply(buffer: TextBuffer): Position {
    this.removed = buffer.remove(this.range);
    return this.range.start;
  }

  revert(buffer: TextBuffer): Position {
    return buffer.insert(this.range.start, this.removed);
  }
}

export class ReplaceCommand implements Command {
  readonly merge = undefined;
  private readonly remove: DeleteCommand;
  private readonly insert: InsertCommand;
  readonly label: string;

  constructor(range: Range, text: string) {
    this.remove = new DeleteCommand(range);
    this.insert = new InsertCommand(range.start, text);
    this.label = "replace " + show(range.start) + "-" + show(range.end) + " with " + quoted(text);
  }

  apply(buffer: TextBuffer): Position {
    this.remove.apply(buffer);
    return this.insert.apply(buffer);
  }

  revert(buffer: TextBuffer): Position {
    this.insert.revert(buffer);
    return this.remove.revert(buffer);
  }
}

// Several commands undone and redone as one.
export class CompositeCommand implements Command {
  readonly merge = undefined;
  readonly label: string;
  private readonly parts: readonly Command[];

  constructor(label: string, parts: readonly Command[]) {
    this.label = label + " (" + String(parts.length) + " edits)";
    this.parts = parts;
  }

  apply(buffer: TextBuffer): Position {
    let cursor: Position = { line: 0, column: 0 };
    for (const part of this.parts) {
      cursor = part.apply(buffer);
    }
    return cursor;
  }

  revert(buffer: TextBuffer): Position {
    let cursor: Position = { line: 0, column: 0 };
    for (let i = this.parts.length - 1; i >= 0; i--) {
      cursor = this.parts[i].revert(buffer);
    }
    return cursor;
  }
}

function quoted(text: string): string {
  return '"' + text.replaceAll("\n", "\\n") + '"';
}
