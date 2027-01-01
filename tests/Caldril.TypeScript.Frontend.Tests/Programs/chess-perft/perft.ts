// Perft: counting the leaves of the legal move tree, the standard test of a move generator.
import { EMPTY, moveText } from "./board.ts";
import type { Board, Move } from "./board.ts";
import { inCheck, legalMoves } from "./movegen.ts";

export interface PerftCounts {
  nodes: number;
  captures: number;
  enPassant: number;
  castles: number;
  promotions: number;
  checks: number;
}

// Classifies a leaf by the move that reached it. An en passant capture is also a capture.
function tally(counts: PerftCounts, board: Board, last: Move): void {
  counts.nodes++;
  counts.captures += last.captured !== EMPTY ? 1 : 0;
  counts.enPassant += last.kind === "enpassant" ? 1 : 0;
  counts.castles += last.kind === "castle" ? 1 : 0;
  counts.promotions += last.promotion !== EMPTY ? 1 : 0;
  counts.checks += inCheck(board) ? 1 : 0;
}

function walk(board: Board, depth: number, counts: PerftCounts): void {
  for (const next of legalMoves(board)) {
    const undo = board.make(next);
    if (depth === 1) {
      tally(counts, board, next);
    } else {
      walk(board, depth - 1, counts);
    }
    board.unmake(next, undo);
  }
}

// The leaves exactly `depth` plies (at least one) below the position.
export function perft(board: Board, depth: number): PerftCounts {
  const counts: PerftCounts = { nodes: 0, captures: 0, enPassant: 0, castles: 0, promotions: 0, checks: 0 };
  walk(board, depth, counts);
  return counts;
}

// The legal moves in coordinate notation, sorted.
export function moveList(board: Board): string[] {
  return legalMoves(board).map(moveText).sort();
}
