// The board: 64 squares (a1 = 0, h8 = 63) holding piece codes, plus the state a move changes.

export type Color = "w" | "b";

// Piece kinds. A white piece's code is its kind (1 to 6); a black piece's is its kind plus 6.
export const EMPTY = 0;
export const PAWN = 1;
export const KNIGHT = 2;
export const BISHOP = 3;
export const ROOK = 4;
export const QUEEN = 5;
export const KING = 6;

export const NO_SQUARE = -1;
export const PIECE_LETTERS = ".PNBRQKpnbrqk";
const FILE_LETTERS = "abcdefgh";

// The castling rights (1 and 2: white's king side and queen side; 4 and 8: black's) that end
// when a piece moves from or to each square: the corners and the kings' squares.
const RIGHTS_LOST: readonly number[] = [
  2, 0, 0, 0, 3, 0, 0, 1,
  0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
  0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
  8, 0, 0, 0, 12, 0, 0, 4,
];

export const makePiece = (color: Color, kind: number): number => (color === "w" ? kind : kind + 6);
export const colorOf = (piece: number): Color => (piece <= 6 ? "w" : "b");
export const kindOf = (piece: number): number => (piece <= 6 ? piece : piece - 6);
export const opposite = (color: Color): Color => (color === "w" ? "b" : "w");
export const castlingRight = (color: Color, kingSide: boolean): number => (kingSide ? 1 : 2) * (color === "w" ? 1 : 4);

export const squareOf = (file: number, rank: number): number => rank * 8 + file;
export const fileOf = (square: number): number => square % 8;
export const rankOf = (square: number): number => Math.floor(square / 8);
export const onBoard = (file: number, rank: number): boolean => file >= 0 && file <= 7 && rank >= 0 && rank <= 7;
export const squareName = (square: number): string => FILE_LETTERS[fileOf(square)] + String(rankOf(square) + 1);

// NO_SQUARE for text that is not a square name.
export function parseSquare(text: string): number {
  const file = text.length === 2 ? FILE_LETTERS.indexOf(text[0]) : -1;
  const rank = text.length === 2 ? "12345678".indexOf(text[1]) : -1;
  return file < 0 || rank < 0 ? NO_SQUARE : squareOf(file, rank);
}

export type MoveKind = "normal" | "double" | "enpassant" | "castle";

export interface Move {
  readonly from: number;
  readonly to: number;
  readonly piece: number;
  readonly captured: number; // EMPTY for a quiet move; the pawn taken for en passant
  readonly promotion: number; // EMPTY, or the piece the pawn becomes
  readonly kind: MoveKind;
}

// Coordinate notation: e2e4, e1g1 for castling, a7a8q for a promotion.
export function moveText(move: Move): string {
  const suffix = move.promotion === EMPTY ? "" : PIECE_LETTERS[kindOf(move.promotion) + 6];
  return squareName(move.from) + squareName(move.to) + suffix;
}

// What make() overwrites and unmake() cannot recompute: castling rights, en passant square,
// halfmove clock.
export type Undo = readonly [number, number, number];

export class Board {
  private readonly squares: number[] = [];
  private readonly kings: [number, number] = [NO_SQUARE, NO_SQUARE];
  side: Color = "w";
  castling = 0;
  epSquare = NO_SQUARE;
  halfmove = 0;
  fullmove = 1;

  constructor() {
    for (let square = 0; square < 64; square++) {
      this.squares.push(EMPTY);
    }
  }

  at(square: number): number {
    return this.squares[square];
  }

  put(square: number, piece: number): void {
    this.squares[square] = piece;
    if (piece !== EMPTY && kindOf(piece) === KING) {
      this.kings[piece === KING ? 0 : 1] = square;
    }
  }

  kingSquare(color: Color): number {
    return this.kings[color === "w" ? 0 : 1];
  }

  make(move: Move): Undo {
    const undo: Undo = [this.castling, this.epSquare, this.halfmove];
    const mover = this.side;
    this.squares[move.from] = EMPTY;
    this.put(move.to, move.promotion === EMPTY ? move.piece : move.promotion);
    this.epSquare = NO_SQUARE;
    switch (move.kind) {
      case "normal":
        break;
      case "double":
        this.epSquare = (move.from + move.to) / 2;
        break;
      case "enpassant":
        this.squares[squareOf(fileOf(move.to), rankOf(move.from))] = EMPTY;
        break;
      case "castle": {
        const [rookFrom, rookTo] = castlingRook(move);
        this.squares[rookTo] = this.squares[rookFrom];
        this.squares[rookFrom] = EMPTY;
        break;
      }
      default: {
        const unreachable: never = move.kind;
        return unreachable;
      }
    }
    this.castling &= ~(RIGHTS_LOST[move.from] | RIGHTS_LOST[move.to]);
    this.halfmove = kindOf(move.piece) === PAWN || move.captured !== EMPTY ? 0 : this.halfmove + 1;
    if (mover === "b") {
      this.fullmove++;
    }
    this.side = opposite(mover);
    return undo;
  }

  unmake(move: Move, undo: Undo): void {
    this.side = opposite(this.side);
    if (this.side === "b") {
      this.fullmove--;
    }
    [this.castling, this.epSquare, this.halfmove] = undo;
    this.put(move.from, move.piece);
    this.squares[move.to] = move.kind === "enpassant" ? EMPTY : move.captured;
    if (move.kind === "enpassant") {
      this.squares[squareOf(fileOf(move.to), rankOf(move.from))] = move.captured;
    } else if (move.kind === "castle") {
      const [rookFrom, rookTo] = castlingRook(move);
      this.squares[rookFrom] = this.squares[rookTo];
      this.squares[rookTo] = EMPTY;
    }
  }
}

// Where the rook stands before and after a castling move.
function castlingRook(move: Move): [number, number] {
  const rank = rankOf(move.from);
  return fileOf(move.to) === 6 ? [squareOf(7, rank), squareOf(5, rank)] : [squareOf(0, rank), squareOf(3, rank)];
}
