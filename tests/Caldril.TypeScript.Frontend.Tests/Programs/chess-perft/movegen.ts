// Move generation: pseudo-legal moves for every piece, attack detection, and the legal filter.
import {
  BISHOP, EMPTY, KING, KNIGHT, PAWN, QUEEN, ROOK,
  castlingRight, colorOf, fileOf, kindOf, makePiece, onBoard, opposite, rankOf, squareOf,
} from "./board.ts";
import type { Board, Color, Move, MoveKind } from "./board.ts";

type Step = readonly [number, number]; // files and ranks moved

const KNIGHT_STEPS: readonly Step[] = [[1, 2], [2, 1], [2, -1], [1, -2], [-1, -2], [-2, -1], [-2, 1], [-1, 2]];
const DIAGONALS: readonly Step[] = [[1, 1], [1, -1], [-1, -1], [-1, 1]];
const STRAIGHTS: readonly Step[] = [[0, 1], [1, 0], [0, -1], [-1, 0]];
const ALL_DIRECTIONS: readonly Step[] = [[0, 1], [1, 1], [1, 0], [1, -1], [0, -1], [-1, -1], [-1, 0], [-1, 1]];

// Whether the nearest piece along one of the steps from the square is `a` or `b`. A slider's
// step repeats across empty squares; a knight's or king's is taken once.
function reaches(board: Board, from: number, steps: readonly Step[], slide: boolean, a: number, b: number): boolean {
  for (const [df, dr] of steps) {
    let file = fileOf(from) + df;
    let rank = rankOf(from) + dr;
    while (onBoard(file, rank)) {
      const piece = board.at(squareOf(file, rank));
      if (piece === a || piece === b) {
        return true;
      }
      if (piece !== EMPTY || !slide) {
        break;
      }
      file += df;
      rank += dr;
    }
  }
  return false;
}

// Whether a piece of colour `by` attacks the square.
export function isAttacked(board: Board, target: number, by: Color): boolean {
  // A white pawn attacks upwards, so an attacking white pawn stands one rank below the target.
  const pawn = makePiece(by, PAWN);
  const pawnRank = rankOf(target) + (by === "w" ? -1 : 1);
  for (const side of [-1, 1]) {
    const file = fileOf(target) + side;
    if (onBoard(file, pawnRank) && board.at(squareOf(file, pawnRank)) === pawn) {
      return true;
    }
  }
  const knight = makePiece(by, KNIGHT);
  const king = makePiece(by, KING);
  const queen = makePiece(by, QUEEN);
  return (
    reaches(board, target, KNIGHT_STEPS, false, knight, knight) ||
    reaches(board, target, ALL_DIRECTIONS, false, king, king) ||
    reaches(board, target, DIAGONALS, true, makePiece(by, BISHOP), queen) ||
    reaches(board, target, STRAIGHTS, true, makePiece(by, ROOK), queen)
  );
}

export const inCheck = (board: Board): boolean => isAttacked(board, board.kingSquare(board.side), opposite(board.side));

function move(from: number, to: number, piece: number, captured: number, kind: MoveKind, promotion: number): Move {
  return { from, to, piece, captured, promotion, kind };
}

function pawnMoves(board: Board, from: number, piece: number, moves: Move[]): void {
  const color = colorOf(piece);
  const file = fileOf(from);
  const rank = rankOf(from);
  const forward = color === "w" ? 1 : -1;
  const startRank = color === "w" ? 1 : 6;

  // A pawn reaching the last rank becomes each of four pieces in turn.
  const arrive = (to: number, captured: number): void => {
    if (rankOf(to) === startRank + 6 * forward) {
      for (const kind of [QUEEN, ROOK, BISHOP, KNIGHT]) {
        moves.push(move(from, to, piece, captured, "normal", makePiece(color, kind)));
      }
    } else {
      moves.push(move(from, to, piece, captured, "normal", EMPTY));
    }
  };

  const ahead = squareOf(file, rank + forward);
  if (board.at(ahead) === EMPTY) {
    arrive(ahead, EMPTY);
    const two = squareOf(file, rank + 2 * forward);
    if (rank === startRank && board.at(two) === EMPTY) {
      moves.push(move(from, two, piece, EMPTY, "double", EMPTY));
    }
  }
  for (const side of [-1, 1]) {
    if (!onBoard(file + side, rank + forward)) {
      continue;
    }
    const to = squareOf(file + side, rank + forward);
    const target = board.at(to);
    if (target !== EMPTY && colorOf(target) !== color) {
      arrive(to, target);
    } else if (to === board.epSquare) {
      moves.push(move(from, to, piece, makePiece(opposite(color), PAWN), "enpassant", EMPTY));
    }
  }
}

function stepMoves(board: Board, from: number, piece: number, steps: readonly Step[], slide: boolean, moves: Move[]): void {
  for (const [df, dr] of steps) {
    let file = fileOf(from) + df;
    let rank = rankOf(from) + dr;
    while (onBoard(file, rank)) {
      const to = squareOf(file, rank);
      const target = board.at(to);
      if (target === EMPTY || colorOf(target) !== colorOf(piece)) {
        moves.push(move(from, to, piece, target, "normal", EMPTY));
      }
      if (target !== EMPTY || !slide) {
        break;
      }
      file += df;
      rank += dr;
    }
  }
}

// Castling: the right is held, king and rook stand at home with empty squares between them,
// and the king is not in check and does not cross an attacked square. Its arrival square is
// tested as every move's is, by the legal filter.
function castlingMoves(board: Board, moves: Move[]): void {
  const color = board.side;
  const home = color === "w" ? 4 : 60;
  const king = makePiece(color, KING);
  const rook = makePiece(color, ROOK);
  const enemy = opposite(color);
  const held = (kingSide: boolean): boolean => (board.castling & castlingRight(color, kingSide)) !== 0;
  const empty = (square: number): boolean => board.at(square) === EMPTY;
  if (board.at(home) !== king || (!held(true) && !held(false)) || isAttacked(board, home, enemy)) {
    return;
  }
  if (held(true) && board.at(home + 3) === rook && empty(home + 1) && empty(home + 2)) {
    if (!isAttacked(board, home + 1, enemy)) {
      moves.push(move(home, home + 2, king, EMPTY, "castle", EMPTY));
    }
  }
  if (held(false) && board.at(home - 4) === rook && empty(home - 1) && empty(home - 2) && empty(home - 3)) {
    if (!isAttacked(board, home - 1, enemy)) {
      moves.push(move(home, home - 2, king, EMPTY, "castle", EMPTY));
    }
  }
}

// Every move that obeys how the pieces move, including ones that leave the mover's king attacked.
export function pseudoLegalMoves(board: Board): Move[] {
  const moves: Move[] = [];
  for (let from = 0; from < 64; from++) {
    const piece = board.at(from);
    if (piece === EMPTY || colorOf(piece) !== board.side) {
      continue;
    }
    const kind = kindOf(piece);
    if (kind === PAWN) {
      pawnMoves(board, from, piece, moves);
    } else if (kind === KNIGHT) {
      stepMoves(board, from, piece, KNIGHT_STEPS, false, moves);
    } else {
      const steps = kind === BISHOP ? DIAGONALS : kind === ROOK ? STRAIGHTS : ALL_DIRECTIONS;
      stepMoves(board, from, piece, steps, kind !== KING, moves);
    }
  }
  castlingMoves(board, moves);
  return moves;
}

// The moves that do not leave the mover's own king attacked: each is made, tested and taken back.
export function legalMoves(board: Board): Move[] {
  const mover = board.side;
  return pseudoLegalMoves(board).filter((candidate) => {
    const undo = board.make(candidate);
    const safe = !isAttacked(board, board.kingSquare(mover), board.side);
    board.unmake(candidate, undo);
    return safe;
  });
}
