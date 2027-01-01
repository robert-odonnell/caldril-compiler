import { BoardError, findConflict, formatBoard, isSolved, parseBoard } from "./board.ts";
import { solve } from "./solver.ts";

const puzzles: { name: string; board: string }[] = [
  {
    name: "easy",
    board: `
      53..7....
      6..195...
      .98....6.
      8...6...3
      4..8.3..1
      7...2...6
      .6....28.
      ...419..5
      ....8..79`,
  },
  {
    name: "hard",
    board: `
      1....7.9.
      .3..2...8
      ..96..5..
      ..53..9..
      .1..8...2
      6....4...
      3......1.
      .4......7
      ..7...3..`,
  },
  {
    name: "contradiction",
    board: `
      11.......
      .........
      .........
      .........
      .........
      .........
      .........
      .........
      .........`,
  },
  { name: "short", board: "123" },
];

for (const { name, board } of puzzles) {
  console.log(`== ${name}`);
  try {
    const grid = parseBoard(board);
    const conflict = findConflict(grid);
    if (conflict !== null) {
      throw new BoardError(`the givens conflict at ${conflict}`);
    }
    const givens = grid.flat().filter((v) => v !== 0).length;
    const result = solve(grid);
    if (result.solved) {
      console.log(formatBoard(result.grid));
      console.log(`solved from ${givens} givens: valid=${isSolved(result.grid)}, ${result.guesses} guesses, ${result.backtracks} backtracks`);
    } else {
      console.log(`no solution (${result.guesses} guesses, ${result.backtracks} backtracks)`);
    }
    console.log(`puzzle untouched: ${grid[0].join("")}`);
  } catch (e) {
    if (e instanceof BoardError) {
      console.log(`bad board: ${e.message}`);
    } else {
      throw e;
    }
  }
}
