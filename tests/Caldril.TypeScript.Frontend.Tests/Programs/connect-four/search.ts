import { COLUMNS, GameOverError } from "./board.ts";
import type { Board } from "./board.ts";
import type { Evaluate } from "./evaluate.ts";

// A win found with d plies of depth to spare scores WIN + d, so nearer wins score higher.
export const WIN = 1000;

export type MoveOrder = "centre-first" | "left-to-right";

export interface SearchOptions {
  readonly depth: number;
  readonly evaluate: Evaluate;
  readonly pruning?: boolean;
  readonly order?: MoveOrder;
  readonly table?: boolean;
}

export interface SearchResult {
  readonly column: number;
  readonly score: number;
  readonly nodes: number;
  readonly cutoffs: number;
  readonly tableHits: number;
}

type Bound = "exact" | "lower" | "upper";

interface TableEntry {
  readonly depth: number;
  readonly score: number;
  readonly bound: Bound;
}

function columnOrder(order: MoveOrder): number[] {
  const columns: number[] = [];
  for (let column = 0; column < COLUMNS; column++) {
    columns.push(column);
  }
  if (order === "left-to-right") {
    return columns;
  }
  const centre = (COLUMNS - 1) / 2;
  return columns.sort((a, b) => Math.abs(a - centre) - Math.abs(b - centre));
}

// Fixed-depth negamax. With pruning it keeps an alpha-beta window; with a table it remembers the
// positions it has scored, which different move orders reach again.
export class Searcher {
  readonly depth: number;
  private readonly evaluate: Evaluate;
  private readonly pruning: boolean;
  private readonly useTable: boolean;
  private readonly order: ReadonlyArray<number>;
  private readonly table = new Map<number, TableEntry>();
  private nodes = 0;
  private cutoffs = 0;
  private tableHits = 0;

  constructor(options: SearchOptions) {
    this.depth = options.depth;
    this.evaluate = options.evaluate;
    this.pruning = options.pruning ?? true;
    this.useTable = options.table ?? true;
    this.order = columnOrder(options.order ?? "centre-first");
  }

  // The best column for the player to move, the first in move order among equals.
  bestMove(board: Board): SearchResult {
    if (board.isOver) {
      throw new GameOverError(-1, board.winner);
    }
    this.table.clear();
    this.nodes = 1;
    this.cutoffs = 0;
    this.tableHits = 0;
    let bestColumn = -1;
    let bestScore = -Infinity;
    let alpha = -Infinity;
    for (const column of this.order) {
      if (!board.canDrop(column)) {
        continue;
      }
      board.drop(column);
      const score = -this.negamax(board, this.depth - 1, -Infinity, -alpha);
      board.undo();
      if (score > bestScore) {
        bestScore = score;
        bestColumn = column;
      }
      if (this.pruning && score > alpha) {
        alpha = score;
      }
    }
    // Adding zero turns a negated draw score into a plain zero.
    return { column: bestColumn, score: bestScore + 0, nodes: this.nodes, cutoffs: this.cutoffs, tableHits: this.tableHits };
  }

  // The value of the position for the player to move, searched `depth` plies further.
  private negamax(board: Board, depth: number, alphaIn: number, betaIn: number): number {
    this.nodes += 1;
    if (board.winner !== undefined) {
      return -(WIN + depth);
    }
    if (board.isFull) {
      return 0;
    }
    if (depth === 0) {
      return this.evaluate(board, board.toMove);
    }
    let alpha = alphaIn;
    let beta = betaIn;
    const key = board.key;
    if (this.useTable) {
      const entry = this.table.get(key);
      if (entry !== undefined && entry.depth >= depth) {
        this.tableHits += 1;
        switch (entry.bound) {
          case "exact":
            return entry.score;
          case "lower":
            alpha = Math.max(alpha, entry.score);
            break;
          case "upper":
            beta = Math.min(beta, entry.score);
            break;
          default: {
            const unreachable: never = entry.bound;
            return unreachable;
          }
        }
        if (alpha >= beta) {
          return entry.score;
        }
      }
    }
    let best = -Infinity;
    const floor = alpha;
    for (const column of this.order) {
      if (!board.canDrop(column)) {
        continue;
      }
      board.drop(column);
      const score = -this.negamax(board, depth - 1, -beta, -alpha);
      board.undo();
      best = Math.max(best, score);
      if (this.pruning) {
        alpha = Math.max(alpha, score);
        if (alpha >= beta) {
          this.cutoffs += 1;
          break;
        }
      }
    }
    if (this.useTable) {
      const bound: Bound = best <= floor ? "upper" : best >= beta ? "lower" : "exact";
      this.table.set(key, { depth, score: best, bound });
    }
    return best;
  }
}

// A won position's score as the number of plies the win takes, or zero when the score is not a win.
export function pliesToWin(score: number, depth: number): number {
  return Math.abs(score) >= WIN ? depth - (Math.abs(score) - WIN) : 0;
}
