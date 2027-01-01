import { Board, COLUMNS, MoveError, ROWS, linesOfFour, sideBySide } from "./board.ts";
import { cellWorth, centreControl, openLines, recountLines } from "./evaluate.ts";
import { analyse, outcome, playGame } from "./match.ts";
import type { Contestant, GameRecord } from "./match.ts";
import { Searcher, pliesToWin } from "./search.ts";

// The lines of four, counted through each cell.
const worth = cellWorth();
const bottomRow = worth.filter((_, index) => index % ROWS === 0);
const centreColumn = worth.slice(3 * ROWS, 4 * ROWS);
console.log(
  `${linesOfFour().length} lines of four on a ${COLUMNS} by ${ROWS} board; through the bottom row's cells ` +
    `${bottomRow.join(" ")}, up column 4 ${centreColumn.join(" ")}`,
);

// Two configurations play each other, each taking both colours, from the empty board and an opening.
const expert: Contestant = { name: "expert", searcher: new Searcher({ depth: 3, evaluate: openLines }) };
const novice: Contestant = { name: "novice", searcher: new Searcher({ depth: 1, evaluate: centreControl() }) };
console.log("expert: depth 3, open lines; novice: depth 1, centre control; both with alpha-beta and a table");
const games: GameRecord[] = [];
let visited = 0;
let recountsAgree = true;
for (const opening of ["", "34"]) {
  for (const [x, o] of [
    [expert, novice],
    [novice, expert],
  ]) {
    const record = playGame(x, o, opening);
    games.push(record);
    visited += record.nodes.X + record.nodes.O;
    recountsAgree = recountsAgree && record.board.lineBalance("X") === recountLines(record.board, "X");
    const start = opening === "" ? "empty board" : `after ${opening}`;
    console.log(`X ${x.name}, O ${o.name}, ${start}: ${record.moves}: ${outcome(record, x, o)}`);
    console.log(`  positions searched: X ${record.nodes.X}, O ${record.nodes.O}; largest search ${record.peak}`);
  }
}
const captions = games.map((record, index) => `game ${index + 1}: ${record.winner ?? "draw"}`);
for (const line of sideBySide(captions, games.map((record) => record.board.render()))) {
  console.log(line);
}
console.log(`the running open-lines count equals a recount on every final board: ${recountsAgree}`);

// Tactical positions, searched with and without pruning.
function variants(depth: number): [string, Searcher][] {
  return [
    ["plain", new Searcher({ depth, evaluate: openLines, pruning: false, order: "left-to-right", table: false })],
    ["alpha-beta", new Searcher({ depth, evaluate: openLines, order: "left-to-right", table: false })],
    ["centre first", new Searcher({ depth, evaluate: openLines, table: false })],
    ["with table", new Searcher({ depth, evaluate: openLines })],
  ];
}
interface Tactic {
  readonly title: string;
  readonly moves: string;
  readonly depth: number;
}
const tactics: ReadonlyArray<Tactic> = [
  { title: "win in one", moves: "112233", depth: 2 },
  { title: "forced block", moves: "434353", depth: 3 },
  { title: "double threat", moves: "4455", depth: 3 },
  { title: "win in three", moves: "717662543223662314572266", depth: 5 },
];
const positions = tactics.map((tactic) => Board.parse(tactic.moves));
const titles = tactics.map((tactic, index) => `${tactic.title}, ${positions[index].toMove} to move`);
for (const line of sideBySide(titles, positions.map((board) => board.render()))) {
  console.log(line);
}
tactics.forEach(({ title, depth }, index) => {
  const analyses = analyse(positions[index], variants(depth));
  const first = analyses[0].result;
  const agree = analyses.every(({ result }) => result.column === first.column && result.score === first.score);
  const plies = pliesToWin(first.score, depth);
  const verdict = plies > 0 ? `wins ${plies === 1 ? "at once" : `in ${plies} plies`}` : `scores ${first.score}`;
  const counts = analyses.map(({ label, result }) => `${label} ${result.nodes}`);
  const hits = analyses.at(-1)?.result.tableHits ?? 0;
  visited += analyses.reduce((sum, { result }) => sum + result.nodes, 0);
  console.log(`${title} at depth ${depth}: column ${first.column + 1} ${verdict}; every search agrees: ${agree}`);
  console.log(`  positions: ${counts.join(", ")} (${hits} table hits)`);
});
console.log(`positions searched in all: ${visited}`);

// Keys and undo.
const reference = Board.parse("4354");
const transposed = Board.parse("5344");
const other = Board.parse("4345");
console.log(
  `4354 and 5344 reach one position: keys ${reference.key} and ${transposed.key}; ` +
    `4345 has another: ${other.key}`,
);
const keyBefore = reference.key;
const picture = reference.render().join("/");
for (const column of [0, 6, 3, 3]) {
  reference.drop(column);
}
let undone = 0;
while (reference.moveCount > 4 && reference.undo()) {
  undone += 1;
}
const restored = reference.key === keyBefore && reference.render().join("/") === picture && reference.moves === "4354";
console.log(`four more discs dropped and ${undone} taken back: position restored: ${restored}`);
const emptied = new Board();
console.log(`undo on an empty board: ${emptied.undo()}; its key is ${emptied.key}`);

// Illegal moves.
function attempt(label: string, action: () => void): void {
  try {
    action();
    console.log(`${label}: allowed`);
  } catch (error) {
    if (!(error instanceof MoveError)) {
      throw error;
    }
    console.log(`${label}: ${error.name}: ${error.message}`);
  }
}
attempt("a seventh disc in column 4", () => Board.parse("4444444"));
attempt("column 8", () => new Board().drop(7));
attempt("column 0 of a move list", () => Board.parse("120"));
attempt("column 2.5", () => new Board().drop(1.5));
const won = Board.parse("1122334");
attempt(`a move after ${won.moves}`, () => won.drop(4));
attempt("a search of that position", () => expert.searcher.bestMove(won));
attempt("a sixth disc in column 4", () => Board.parse("444444"));
