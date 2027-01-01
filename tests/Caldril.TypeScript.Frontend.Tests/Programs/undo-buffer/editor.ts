import { position, TextBuffer } from "./buffer.ts";
import type { Position } from "./buffer.ts";
import { CompositeCommand, DeleteCommand, InsertCommand, ReplaceCommand } from "./commands.ts";
import type { Command } from "./commands.ts";

export class Editor {
  readonly buffer: TextBuffer;
  cursor: Position = position(0, 0);
  private undoStack: Command[] = [];
  private redoStack: Command[] = [];
  private readonly limit: number;
  private savedAt: Command | undefined = undefined;
  dropped = 0;

  constructor(text: string, historyLimit: number) {
    this.buffer = new TextBuffer(text);
    this.limit = historyLimit;
  }

  private run(command: Command, mergeable: boolean): void {
    this.cursor = command.apply(this.buffer);
    this.redoStack = [];
    const previous = this.top();
    const merged = mergeable && previous !== undefined && previous.merge !== undefined ? previous.merge(command) : undefined;
    if (merged !== undefined) {
      this.undoStack[this.undoStack.length - 1] = merged;
      return;
    }
    this.undoStack.push(command);
    if (this.undoStack.length > this.limit) {
      this.undoStack.shift();
      this.dropped++;
    }
  }

  moveTo(line: number, column: number): void {
    this.cursor = this.buffer.clamp(position(line, column));
  }

  type(text: string): void {
    this.run(new InsertCommand(this.cursor, text), true);
  }

  insertAt(at: Position, text: string): void {
    this.run(new InsertCommand(at, text), false);
  }

  deleteRange(start: Position, end: Position): void {
    this.run(new DeleteCommand({ start, end }), false);
  }

  backspace(): void {
    const at = this.cursor;
    if (at.column > 0) {
      this.deleteRange(position(at.line, at.column - 1), at);
    } else if (at.line > 0) {
      this.deleteRange(position(at.line - 1, this.buffer.line(at.line - 1).length), at);
    }
  }

  // Replaces every occurrence as a single undo step; returns the number replaced.
  replaceAll(needle: string, replacement: string): number {
    const parts: Command[] = [];
    const scratch = new TextBuffer(this.buffer.text());
    let from = position(0, 0);
    for (;;) {
      const found = scratch.find(needle, from);
      if (found === undefined) {
        break;
      }
      const command = new ReplaceCommand({ start: found, end: position(found.line, found.column + needle.length) }, replacement);
      from = command.apply(scratch);
      parts.push(new ReplaceCommand({ start: found, end: position(found.line, found.column + needle.length) }, replacement));
    }
    if (parts.length > 0) {
      this.run(new CompositeCommand("replace all " + needle, parts), false);
    }
    return parts.length;
  }

  undo(): string | undefined {
    if (this.undoStack.length === 0) {
      return undefined;
    }
    const command = this.undoStack[this.undoStack.length - 1];
    this.undoStack.pop();
    this.cursor = command.revert(this.buffer);
    this.redoStack.push(command);
    return command.label;
  }

  redo(): string | undefined {
    if (this.redoStack.length === 0) {
      return undefined;
    }
    const command = this.redoStack[this.redoStack.length - 1];
    this.redoStack.pop();
    this.cursor = command.apply(this.buffer);
    this.undoStack.push(command);
    return command.label;
  }

  private top(): Command | undefined {
    return this.undoStack.length > 0 ? this.undoStack[this.undoStack.length - 1] : undefined;
  }

  // The buffer is unmodified while the command on top of the undo stack is the one
  // that was there when it was saved.
  markSaved(): void {
    this.savedAt = this.top();
  }

  get modified(): boolean {
    return this.top() !== this.savedAt;
  }

  history(): string[] {
    return this.undoStack.map((command) => command.label);
  }

  get redoable(): number {
    return this.redoStack.length;
  }
}
