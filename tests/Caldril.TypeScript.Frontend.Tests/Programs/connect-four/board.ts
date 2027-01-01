export type Player = "X" | "O";

export const COLUMNS = 7;
export const ROWS = 6;

export function opponent(player: Player): Player {
  return player === "X" ? "O" : "X";
}

// Columns are numbered from zero in calls and from one in move lists ("4435" opens in the centre).
export abstract class MoveError extends Error {
  readonly column: number;

  constructor(name: string, column: number, message: string) {
    super(message);
    this.name = name;
    this.column = column;
  }
}

export class ColumnRangeError extends MoveError {
  constructor(column: number) {
    super("ColumnRangeError", column, `there is no column ${column + 1}: columns run from 1 to ${COLUMNS}`);
  }
}

export class ColumnFullError extends MoveError {
  constructor(column: number) {
    super("ColumnFullError", column, `column ${column + 1} already holds ${ROWS} discs`);
  }
}

export class GameOverError extends MoveError {
  readonly winner: Player | undefined;

  constructor(column: number, winner: Player | undefined) {
    super("GameOverError", column, winner === undefined ? "the board is full" : `${winner} has already won`);
    this.winner = winner;
  }
}

const DIRECTIONS: ReadonlyArray<[number, number]> = [
  [1, 0],
  [0, 1],
  [1, 1],
  [1, -1],
];

// Every horizontal, vertical and diagonal line of four cells, as cell indices: 69 on a 7 by 6 board.
export function linesOfFour(): number[][] {
  const lines: number[][] = [];
  for (const [stepColumn, stepRow] of DIRECTIONS) {
    for (let column = 0; column + 3 * stepColumn < COLUMNS; column++) {
      for (let row = 0; row < ROWS; row++) {
        const lastRow = row + 3 * stepRow;
        if (lastRow < 0 || lastRow >= ROWS) {
          continue;
        }
        const line: number[] = [];
        for (let i = 0; i < 4; i++) {
          line.push((column + i * stepColumn) * ROWS + row + i * stepRow);
        }
        lines.push(line);
      }
    }
  }
  return lines;
}

// What a line is worth to a player with 0 to 4 discs in it, while the other player has none there.
export const LINE_VALUES: ReadonlyArray<number> = [0, 1, 4, 16, 64];

export class Board {
  // Column by column, bottom disc first: the cell of column c and row r is at c * ROWS + r.
  private readonly cells: (Player | undefined)[] = [];
  private readonly heights: number[] = [];
  private readonly history: number[] = [];
  // One power of two per cell, seven to a column so that sums never carry between columns.
  private readonly weights: number[] = [];
  // The lines of four through each cell, and each player's discs in every line.
  private readonly linesAt: number[][] = [];
  private readonly held: Record<Player, number[]> = { X: [], O: [] };
  private occupied = 0;
  private stonesOfX = 0;
  // The worth of X's open lines less that of O's, kept up to date as discs come and go.
  private balance = 0;
  private victor: Player | undefined = undefined;

  constructor() {
    let weight = 1;
    for (let column = 0; column < COLUMNS; column++) {
      this.heights.push(0);
      for (let row = 0; row < ROWS; row++) {
        this.cells.push(undefined);
        this.linesAt.push([]);
        this.weights.push(weight);
        weight *= 2;
      }
      weight *= 2;
    }
    linesOfFour().forEach((line, id) => {
      this.held.X.push(0);
      this.held.O.push(0);
      for (const index of line) {
        this.linesAt[index].push(id);
      }
    });
  }

  // Replays a move list such as "44354".
  static parse(moves: string): Board {
    const board = new Board();
    for (const digit of moves) {
      board.drop("1234567".indexOf(digit));
    }
    return board;
  }

  get toMove(): Player {
    return this.history.length % 2 === 0 ? "X" : "O";
  }

  get moveCount(): number {
    return this.history.length;
  }

  get winner(): Player | undefined {
    return this.victor;
  }

  get isFull(): boolean {
    return this.history.length === COLUMNS * ROWS;
  }

  get isOver(): boolean {
    return this.victor !== undefined || this.isFull;
  }

  get moves(): string {
    return this.history.map((column) => column + 1).join("");
  }

  // Identifies the position: the discs of the player to move plus every disc, as one exact integer
  // below 2^49. Two positions with the same key have the same discs in the same cells.
  get key(): number {
    const mine = this.toMove === "X" ? this.stonesOfX : this.occupied - this.stonesOfX;
    return mine + this.occupied;
  }

  at(index: number): Player | undefined {
    return this.cells[index];
  }

  // The open-lines score from one player's side: positive when their lines are worth more.
  lineBalance(player: Player): number {
    return player === "X" ? this.balance : -this.balance;
  }

  canDrop(column: number): boolean {
    return this.heights[column] < ROWS;
  }

  drop(column: number): void {
    if (!Number.isInteger(column) || column < 0 || column >= COLUMNS) {
      throw new ColumnRangeError(column);
    }
    if (this.isOver) {
      throw new GameOverError(column, this.victor);
    }
    const row = this.heights[column];
    if (row >= ROWS) {
      throw new ColumnFullError(column);
    }
    const player = this.toMove;
    const index = column * ROWS + row;
    this.cells[index] = player;
    this.heights[column] = row + 1;
    this.history.push(column);
    this.occupied += this.weights[index];
    if (player === "X") {
      this.stonesOfX += this.weights[index];
    }
    if (this.count(index, player, 1)) {
      this.victor = player;
    }
  }

  // Takes back the last disc; returns false when there is none.
  undo(): boolean {
    const column = this.history.at(-1);
    if (column === undefined) {
      return false;
    }
    this.history.pop();
    const row = this.heights[column] - 1;
    const index = column * ROWS + row;
    // With the move gone from the history, it is its player's turn again.
    const player = this.toMove;
    if (player === "X") {
      this.stonesOfX -= this.weights[index];
    }
    this.count(index, player, -1);
    this.occupied -= this.weights[index];
    this.cells[index] = undefined;
    this.heights[column] = row;
    this.victor = undefined;
    return true;
  }

  // Adds a disc to (or with -1 takes it from) every line through a cell, adjusting the balance, and
  // tells whether one of those lines now holds four of the player's discs.
  private count(index: number, player: Player, change: number): boolean {
    const mine = this.held[player];
    const theirs = this.held[opponent(player)];
    const sign = player === "X" ? 1 : -1;
    let four = false;
    for (const line of this.linesAt[index]) {
      const before = mine[line];
      const after = before + change;
      mine[line] = after;
      if (theirs[line] === 0) {
        this.balance += sign * (LINE_VALUES[after] - LINE_VALUES[before]);
      } else if (before === 0 || after === 0) {
        // The line stops being open to the other player, or opens to them again.
        this.balance += sign * change * LINE_VALUES[theirs[line]];
      }
      four = four || after === 4;
    }
    return four;
  }

  // The rows from the top down, then the column numbers.
  render(): string[] {
    const lines: string[] = [];
    for (let row = ROWS - 1; row >= 0; row--) {
      const symbols: string[] = [];
      for (let column = 0; column < COLUMNS; column++) {
        symbols.push(this.cells[column * ROWS + row] ?? ".");
      }
      lines.push(symbols.join(" "));
    }
    lines.push("1 2 3 4 5 6 7");
    return lines;
  }
}

// Lays text blocks out next to each other, each under its caption.
export function sideBySide(captions: ReadonlyArray<string>, blocks: ReadonlyArray<ReadonlyArray<string>>): string[] {
  const widths = blocks.map((block, index) => Math.max(captions[index].length, ...block.map((line) => line.length)));
  const height = Math.max(...blocks.map((block) => block.length));
  const lines = [captions.map((caption, index) => caption.padEnd(widths[index])).join("    ").trimEnd()];
  for (let row = 0; row < height; row++) {
    const parts = blocks.map((block, index) => (block.at(row) ?? "").padEnd(widths[index]));
    lines.push(parts.join("    ").trimEnd());
  }
  return lines;
}
