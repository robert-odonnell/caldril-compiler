// Playing moves given in coordinate notation, and telling how a position stands.
import { moveText } from "./board.ts";
import type { Board } from "./board.ts";
import { inCheck, legalMoves } from "./movegen.ts";

export type Status = "checkmate" | "stalemate" | "check" | "ongoing";

export class IllegalMoveError extends Error {
  readonly move: string;
  readonly ply: number;

  constructor(move: string, ply: number, legalCount: number) {
    super(`'${move}' is not one of the ${legalCount} legal moves`);
    this.name = "IllegalMoveError";
    this.move = move;
    this.ply = ply;
  }
}

export function status(board: Board): Status {
  const canMove = legalMoves(board).length > 0;
  if (inCheck(board)) {
    return canMove ? "check" : "checkmate";
  }
  return canMove ? "ongoing" : "stalemate";
}

// Plays space-separated moves on the board and returns how many. The first move that is not
// legal stops the line with an error, the board standing where the line broke off.
export function play(board: Board, line: string): number {
  let ply = 0;
  for (const text of line.split(" ")) {
    const legal = legalMoves(board);
    const chosen = legal.find((candidate) => moveText(candidate) === text);
    if (chosen === undefined) {
      throw new IllegalMoveError(text, ply + 1, legal.length);
    }
    board.make(chosen);
    ply++;
  }
  return ply;
}
