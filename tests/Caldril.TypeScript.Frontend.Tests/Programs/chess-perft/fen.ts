// Forsyth-Edwards Notation: reading a position with validation, and writing one back.
import { Board, EMPTY, KING, NO_SQUARE, PAWN, PIECE_LETTERS, kindOf, parseSquare, rankOf, squareName, squareOf } from "./board.ts";

const RIGHT_LETTERS = "KQkq"; // letter i is bit i of the castling rights

export class FenError extends Error {
  readonly field: string;
  readonly position: number;

  constructor(field: string, position: number, detail: string) {
    super(`${field}: ${detail}`);
    this.name = "FenError";
    this.field = field;
    this.position = position;
  }
}

// Each space-separated field with the offset where it starts.
function splitFields(fen: string): [string, number][] {
  const fields: [string, number][] = [];
  let offset = 0;
  for (const part of fen.split(" ")) {
    if (part !== "") {
      fields.push([part, offset]);
    }
    offset += part.length + 1;
  }
  return fields;
}

const isDigit = (ch: string): boolean => ch >= "0" && ch <= "9";

function parsePlacement(board: Board, text: string, offset: number): void {
  let rank = 7;
  let file = 0;
  let kings = "";
  for (let i = 0; i < text.length; i++) {
    const ch = text[i];
    if (ch === "/") {
      if (file !== 8 || rank === 0) {
        throw new FenError("placement", offset + i, `rank ${rank + 1} ends after ${file} files`);
      }
      rank--;
      file = 0;
      continue;
    }
    const run = "12345678".indexOf(ch) + 1; // 0 when the character is not a run of empty squares
    const piece = run > 0 ? EMPTY : PIECE_LETTERS.indexOf(ch);
    const width = run > 0 ? run : 1;
    if (piece < 0 || ch === ".") {
      throw new FenError("placement", offset + i, `unknown piece '${ch}'`);
    }
    if (file + width > 8) {
      throw new FenError("placement", offset + i, `rank ${rank + 1} is too long`);
    }
    if (piece !== EMPTY) {
      if (kindOf(piece) === PAWN && (rank === 0 || rank === 7)) {
        throw new FenError("placement", offset + i, `pawn on rank ${rank + 1}`);
      }
      kings += kindOf(piece) === KING ? ch : "";
      board.put(squareOf(file, rank), piece);
    }
    file += width;
  }
  if (rank !== 0 || file !== 8) {
    throw new FenError("placement", offset + text.length, `ends on rank ${rank + 1} after ${file} files`);
  }
  if (kings !== "Kk" && kings !== "kK") {
    throw new FenError("placement", offset, `needs one king a side, found '${kings}'`);
  }
}

function parseCastling(text: string, offset: number): number {
  let rights = 0;
  for (let i = 0; i < text.length && text !== "-"; i++) {
    const bit = RIGHT_LETTERS.indexOf(text[i]);
    if (bit < 0 || (rights & (1 << bit)) !== 0) {
      throw new FenError("castling", offset + i, `'${text[i]}' is ${bit < 0 ? "not a right" : "repeated"}`);
    }
    rights |= 1 << bit;
  }
  return rights;
}

function parseCounter(field: string, text: string, offset: number): number {
  for (let i = 0; i < text.length; i++) {
    if (!isDigit(text[i])) {
      throw new FenError(field, offset + i, `'${text}' is not a number`);
    }
  }
  return parseInt(text, 10);
}

// Reads the four position fields; the two move counters may be left out.
export function parseFen(fen: string): Board {
  const fields = splitFields(fen);
  const fieldCount = fields.length;
  if (fieldCount !== 4 && fieldCount !== 6) {
    throw new FenError("fields", 0, `expected 4 or 6 fields, found ${fields.length}`);
  }
  const board = new Board();
  parsePlacement(board, fields[0][0], fields[0][1]);

  const [side, sideAt] = fields[1];
  if (side !== "w" && side !== "b") {
    throw new FenError("side", sideAt, `'${side}' is not w or b`);
  }
  board.side = side;
  board.castling = parseCastling(fields[2][0], fields[2][1]);

  const [ep, epAt] = fields[3];
  if (ep !== "-") {
    const square = parseSquare(ep);
    const wanted = side === "w" ? 5 : 2;
    if (square === NO_SQUARE || rankOf(square) !== wanted) {
      throw new FenError("en passant", epAt, `'${ep}' is not a square on rank ${wanted + 1}`);
    }
    board.epSquare = square;
  }
  if (fieldCount === 6) {
    board.halfmove = parseCounter("halfmove", fields[4][0], fields[4][1]);
    board.fullmove = parseCounter("fullmove", fields[5][0], fields[5][1]);
  }
  return board;
}

export function toFen(board: Board): string {
  const ranks: string[] = [];
  for (let rank = 7; rank >= 0; rank--) {
    let text = "";
    let empty = 0;
    for (let file = 0; file < 8; file++) {
      const piece = board.at(squareOf(file, rank));
      if (piece === EMPTY) {
        empty++;
      } else {
        text += (empty > 0 ? String(empty) : "") + PIECE_LETTERS[piece];
        empty = 0;
      }
    }
    ranks.push(text + (empty > 0 ? String(empty) : ""));
  }
  let rights = "";
  for (let bit = 0; bit < 4; bit++) {
    rights += (board.castling & (1 << bit)) !== 0 ? RIGHT_LETTERS[bit] : "";
  }
  const ep = board.epSquare === NO_SQUARE ? "-" : squareName(board.epSquare);
  const state = [board.side, rights === "" ? "-" : rights, ep, String(board.halfmove), String(board.fullmove)];
  return `${ranks.join("/")} ${state.join(" ")}`;
}
