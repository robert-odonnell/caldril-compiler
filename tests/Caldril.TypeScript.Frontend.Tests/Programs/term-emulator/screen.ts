import { DEFAULT_ATTRS, PALETTE, attrMark, blankCell } from "./cells.ts";
import type { Attributes, Cell } from "./cells.ts";
import { OMITTED } from "./parser.ts";
import type { Action, Control } from "./parser.ts";

interface SavedCursor {
  readonly row: number;
  readonly col: number;
  readonly attrs: Attributes;
}

function blankRow(cols: number): Cell[] {
  const cells: Cell[] = [];
  for (let c = 0; c < cols; c++) {
    cells.push(blankCell());
  }
  return cells;
}

// A grid of cells with a cursor, current attributes and a scroll region. Printing in the last
// column leaves the cursor there with a wrap pending; the next printed character wraps first.
export class Screen {
  readonly rows: number;
  readonly cols: number;
  readonly problems: string[] = [];
  private readonly grid: Cell[][] = [];
  private row = 0;
  private col = 0;
  private attrs: Attributes = DEFAULT_ATTRS;
  private wrapPending = false;
  private top = 0;
  private bottom: number;
  private saved: SavedCursor | undefined = undefined;

  constructor(rows: number, cols: number) {
    this.rows = rows;
    this.cols = cols;
    this.bottom = rows - 1;
    for (let r = 0; r < rows; r++) {
      this.grid.push(blankRow(cols));
    }
  }

  get cursor(): [number, number] {
    return [this.row, this.col];
  }

  apply(action: Action): void {
    switch (action.kind) {
      case "print":
        this.print(action.ch);
        break;
      case "control":
        this.control(action.control);
        break;
      case "escape":
        this.escape(action.final);
        break;
      case "csi":
        if (action.isPrivate) {
          this.problems.push(`unsupported private sequence CSI ? ${action.final}`);
        } else {
          this.csi(action.final, action.params);
        }
        break;
      case "malformed":
        this.problems.push(`offset ${action.offset}: ${action.text} (${action.reason})`);
        break;
      default: {
        const unreachable: never = action;
        return unreachable;
      }
    }
  }

  private moveTo(row: number, col: number): void {
    this.row = Math.max(0, Math.min(this.rows - 1, row));
    this.col = Math.max(0, Math.min(this.cols - 1, col));
    this.wrapPending = false;
  }

  private print(ch: string): void {
    if (this.wrapPending) {
      this.col = 0;
      this.lineFeed();
    }
    this.grid[this.row][this.col] = { ch, attrs: this.attrs };
    if (this.col === this.cols - 1) {
      this.wrapPending = true;
    } else {
      this.col += 1;
    }
  }

  private control(control: Control): void {
    switch (control) {
      case "bell":
        break;
      case "backspace":
        this.moveTo(this.row, this.col - 1);
        break;
      case "tab":
        this.moveTo(this.row, (Math.floor(this.col / 8) + 1) * 8);
        break;
      case "linefeed":
        this.lineFeed();
        break;
      case "return":
        this.moveTo(this.row, 0);
        break;
      default: {
        const unreachable: never = control;
        return unreachable;
      }
    }
  }

  // At the bottom margin the region scrolls; on the last row outside it nothing moves.
  private lineFeed(): void {
    this.wrapPending = false;
    if (this.row === this.bottom) {
      this.scrollUp(this.top, this.bottom);
    } else if (this.row < this.rows - 1) {
      this.row += 1;
    }
  }

  private reverseIndex(): void {
    this.wrapPending = false;
    if (this.row === this.top) {
      this.scrollDown(this.top, this.bottom);
    } else if (this.row > 0) {
      this.row -= 1;
    }
  }

  // Rows first to last move up by one: the first is lost and a blank row enters at the end.
  private scrollUp(first: number, last: number): void {
    this.grid.splice(first, 1);
    this.grid.splice(last, 0, blankRow(this.cols));
  }

  private scrollDown(first: number, last: number): void {
    this.grid.splice(last, 1);
    this.grid.splice(first, 0, blankRow(this.cols));
  }

  private escape(final: string): void {
    if (final === "7") {
      this.saved = { row: this.row, col: this.col, attrs: this.attrs };
    } else if (final === "8") {
      this.restoreCursor();
    } else if (final === "M") {
      this.reverseIndex();
    } else {
      this.problems.push(`unsupported escape ESC ${final}`);
    }
  }

  private restoreCursor(): void {
    const saved = this.saved;
    if (saved === undefined) {
      this.attrs = DEFAULT_ATTRS;
      this.moveTo(0, 0);
    } else {
      this.attrs = saved.attrs;
      this.moveTo(saved.row, saved.col);
    }
  }

  private csi(final: string, params: ReadonlyArray<number>): void {
    const arg = (index: number, fallback: number): number => {
      const value = index < params.length ? params[index] : OMITTED;
      return value === OMITTED ? fallback : value;
    };
    const count = Math.max(1, arg(0, 1));
    switch (final) {
      case "A":
        this.moveTo(Math.max(this.row - count, this.row >= this.top ? this.top : 0), this.col);
        break;
      case "B":
        this.moveTo(Math.min(this.row + count, this.row <= this.bottom ? this.bottom : this.rows - 1), this.col);
        break;
      case "C":
        this.moveTo(this.row, this.col + count);
        break;
      case "D":
        this.moveTo(this.row, this.col - count);
        break;
      case "H":
        this.moveTo(count - 1, Math.max(1, arg(1, 1)) - 1);
        break;
      case "J":
        this.eraseDisplay(arg(0, 0));
        break;
      case "K":
        this.eraseLine(arg(0, 0));
        break;
      case "L":
        this.shiftLines(count, true);
        break;
      case "M":
        this.shiftLines(count, false);
        break;
      case "m":
        this.selectGraphics(params);
        break;
      case "r":
        this.setRegion(arg(0, 1), arg(1, this.rows));
        break;
      default:
        this.problems.push(`unsupported sequence CSI ${final}`);
        break;
    }
  }

  private eraseCells(row: number, from: number, to: number): void {
    for (let c = from; c < to; c++) {
      this.grid[row][c] = blankCell();
    }
  }

  // Mode 0 erases from the cursor to the end, 1 from the start through the cursor, 2 everything.
  private eraseLine(mode: number): void {
    if (mode === 0) {
      this.eraseCells(this.row, this.col, this.cols);
    } else if (mode === 1) {
      this.eraseCells(this.row, 0, this.col + 1);
    } else if (mode === 2) {
      this.eraseCells(this.row, 0, this.cols);
    } else {
      this.problems.push(`unsupported erase mode ${mode}`);
    }
  }

  private eraseDisplay(mode: number): void {
    this.eraseLine(mode);
    if (mode <= 2) {
      const from = mode === 0 ? this.row + 1 : 0;
      const to = mode === 1 ? this.row : this.rows;
      for (let r = from; r < to; r++) {
        this.eraseCells(r, 0, this.cols);
      }
    }
  }

  // Inserts or deletes lines at the cursor row, inside the scroll region only.
  private shiftLines(count: number, insert: boolean): void {
    if (this.row < this.top || this.row > this.bottom) {
      return;
    }
    const times = Math.min(count, this.bottom - this.row + 1);
    for (let i = 0; i < times; i++) {
      if (insert) {
        this.scrollDown(this.row, this.bottom);
      } else {
        this.scrollUp(this.row, this.bottom);
      }
    }
    this.moveTo(this.row, 0);
  }

  private setRegion(top: number, bottom: number): void {
    if (top < 1 || bottom > this.rows || top >= bottom) {
      this.problems.push(`invalid scroll region ${top};${bottom}`);
      return;
    }
    this.top = top - 1;
    this.bottom = bottom - 1;
    this.moveTo(0, 0);
  }

  private selectGraphics(params: ReadonlyArray<number>): void {
    for (const param of params.length === 0 ? [0] : params) {
      const code = param === OMITTED ? 0 : param;
      if (code === 0) {
        this.attrs = DEFAULT_ATTRS;
      } else if (code === 1 || code === 22) {
        this.attrs = { ...this.attrs, bold: code === 1 };
      } else if (code === 4 || code === 24) {
        this.attrs = { ...this.attrs, underline: code === 4 };
      } else if (code === 7 || code === 27) {
        this.attrs = { ...this.attrs, inverse: code === 7 };
      } else if (code >= 30 && code <= 37) {
        this.attrs = { ...this.attrs, fg: PALETTE[code - 30] };
      } else if (code >= 40 && code <= 47) {
        this.attrs = { ...this.attrs, bg: PALETTE[code - 40] };
      } else if (code === 39) {
        this.attrs = { ...this.attrs, fg: "default" };
      } else if (code === 49) {
        this.attrs = { ...this.attrs, bg: "default" };
      } else {
        this.problems.push(`unsupported SGR ${code}`);
      }
    }
  }

  text(row: number): string {
    return this.grid[row].map((cell) => cell.ch).join("");
  }

  marks(row: number): string {
    return this.grid[row].map((cell) => attrMark(cell.attrs)).join("");
  }

  // Every row without its trailing blanks, separated by bars.
  compact(): string {
    return this.grid.map((cells) => cells.map((cell) => cell.ch).join("").trimEnd()).join("|");
  }
}
