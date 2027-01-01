import { FenError, parseFen, toFen } from "./fen.ts";
import { IllegalMoveError, play, status } from "./game.ts";
import { moveList, perft } from "./perft.ts";

const START = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
const KIWIPETE = "r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq -";
const POSITION_3 = "8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - -";
const POSITION_4 = "r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1";

interface Suite {
  readonly name: string;
  readonly fen: string;
  // The published leaf counts for depths 1, 2, ... and the published breakdown at the last
  // depth: captures, en passant captures, castles, promotions, checks.
  readonly nodes: readonly number[];
  readonly breakdown: readonly number[];
  readonly listMoves: boolean;
}

const SUITES: readonly Suite[] = [
  { name: "start", fen: START, nodes: [20, 400, 8902], breakdown: [34, 0, 0, 0, 12], listMoves: false },
  { name: "kiwipete", fen: KIWIPETE, nodes: [48, 2039], breakdown: [351, 1, 91, 0, 3], listMoves: true },
  { name: "position 3", fen: POSITION_3, nodes: [14, 191, 2812], breakdown: [209, 2, 0, 0, 267], listMoves: true },
  { name: "position 4", fen: POSITION_4, nodes: [6, 264], breakdown: [87, 0, 6, 48, 10], listMoves: true },
];

function sameNumbers(a: readonly number[], b: readonly number[]): boolean {
  return a.length === b.length && a.every((value, i) => value === b[i]);
}

let leaves = 0;
let agreeing = 0;
let unchanged = 0;
for (const suite of SUITES) {
  const board = parseFen(suite.fen);
  const before = toFen(board);
  console.log(`${suite.name}: ${before}`);
  const found: number[] = [];
  let breakdown: number[] = [];
  for (let depth = 1; depth <= suite.nodes.length; depth++) {
    const counts = perft(board, depth);
    found.push(counts.nodes);
    breakdown = [counts.captures, counts.enPassant, counts.castles, counts.promotions, counts.checks];
    leaves += counts.nodes;
  }
  agreeing += sameNumbers(found, suite.nodes) && sameNumbers(breakdown, suite.breakdown) ? 1 : 0;
  unchanged += toFen(board) === before ? 1 : 0;
  console.log(`  perft depths 1 to ${found.length}: ${found.join(" ")} (published ${suite.nodes.join(" ")})`);
  const [captures, enPassant, castles, promotions, checks] = breakdown;
  console.log(
    `  depth ${found.length}: captures ${captures}, en passant ${enPassant}, castles ${castles}, ` +
      `promotions ${promotions}, checks ${checks}`,
  );
  if (suite.listMoves) {
    const moves = moveList(board);
    for (let start = 0; start < moves.length; start += 16) {
      console.log(`  moves: ${moves.slice(start, start + 16).join(" ")}`);
    }
  }
}
console.log(`agree with the published counts: ${agreeing} of ${SUITES.length}; boards unchanged: ${unchanged}; leaves: ${leaves}`);

console.log("-- games");
const LINES: readonly (readonly [string, string, string])[] = [
  ["scholar's mate", START, "e2e4 e7e5 d1h5 b8c6 f1c4 g8f6 h5f7"],
  ["en passant", START, "e2e4 a7a6 e4e5 d7d5 e5d6"],
  ["castling", START, "e2e4 e7e5 g1f3 b8c6 f1c4 f8c5 e1g1 g8f6"],
  ["rights lost", "r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1", "h1h7 a8a1 e1e2 e8d8"],
  ["underpromotion", "8/5P1k/8/8/8/8/8/K7 w - - 0 1", "f7f8n h7h8 f8g6"],
  ["stalemate", "7k/8/5QK1/8/8/8/8/8 w - - 0 1", "f6f7"],
  ["pinned knight", "4kb2/8/8/8/8/8/3N4/4K2R b K - 0 1", "f8b4"],
];
for (const [title, fen, moves] of LINES) {
  const board = parseFen(fen);
  const plies = play(board, moves);
  console.log(`${title}: ${toFen(board)}`);
  const replies = moveList(board);
  const shown = replies.slice(0, 6).join(" ") + (replies.length > 6 ? " ..." : "");
  console.log(`  after ${plies} plies ${status(board)}, ${replies.length} legal${replies.length > 0 ? ": " + shown : ""}`);
}

console.log("-- errors");
const BAD_FENS: readonly string[] = [
  "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP w KQkq - 0 1",
  "rnbqkbnr/pppppppp/8/8/4x3/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1",
  "rnbqkbnr/ppppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1",
  "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPP1/RNBQKBNP w KQkq - 0 1",
  "rnbq1bnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQ - 0 1",
  "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQxq - 0 1",
  "rnbqkbnr/pppp1ppp/8/4p3/4P3/8/PPPP1PPP/RNBQKBNR w KQkq e3 0 2",
  "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 one",
  "8/8/8/8/8/8/8/K6k w -",
];
for (const fen of BAD_FENS) {
  try {
    console.log(`accepted ${toFen(parseFen(fen))}`);
  } catch (error) {
    if (!(error instanceof FenError)) {
      throw error;
    }
    console.log(`FenError at ${error.position}: ${error.message}`);
  }
}
for (const [fen, moves] of [[START, "e2e4 e7e5 e1e3"], [KIWIPETE, "e1g1 h3g2 a2a3 g2f1q a3a4"]]) {
  const board = parseFen(fen);
  try {
    console.log(`played ${play(board, moves)} plies`);
  } catch (error) {
    if (!(error instanceof IllegalMoveError)) {
      throw error;
    }
    console.log(`IllegalMoveError at ply ${error.ply}: ${error.message}; position is ${status(board)}`);
  }
}
