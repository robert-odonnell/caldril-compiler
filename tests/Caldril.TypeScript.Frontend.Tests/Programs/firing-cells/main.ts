type Board = string[];

// Brian's Brain has firing, refractory and resting cells.
function neighbors(board: Board, row: number, col: number): number {
  let firing = 0;
  for (let dy = -1; dy <= 1; dy++) {
    for (let dx = -1; dx <= 1; dx++) {
      if (dx === 0 && dy === 0) continue;
      const y = row + dy;
      const x = col + dx;
      if (y < 0 || x < 0) continue;
      if (board.at(y)?.charAt(x) === "*") firing++;
    }
  }
  return firing;
}

function advance(board: Board): Board {
  const next: Board = [];
  for (let row = 0; row < board.length; row++) {
    let line = "";
    for (let col = 0; col < board[row].length; col++) {
      switch (board[row][col]) {
        case "*":
          line += "+";
          break;
        case "+":
          line += ".";
          break;
        case ".":
          line += neighbors(board, row, col) === 2 ? "*" : ".";
          break;
        default:
          throw new Error(`invalid cell at ${row},${col}`);
      }
    }
    next.push(line);
  }
  return next;
}

function census(board: Board): string {
  let active = 0;
  let cooling = 0;
  for (const line of board) {
    for (const cell of line) {
      if (cell === "*") active++;
      if (cell === "+") cooling++;
    }
  }
  return `firing ${active}, cooling ${cooling}`;
}

function simulate(seed: Board, steps: number): void {
  let board = seed;
  for (let tick = 0; tick <= steps; tick++) {
    console.log(`generation ${tick}: ${census(board)}`);
    for (const line of board) {
      console.log(`  ${line}`);
    }
    if (tick < steps) board = advance(board);
  }
}

simulate([
  ".......",
  "..**...",
  "....*..",
  ".......",
], 4);

simulate([
  "*+.",
  "*..",
  "...",
], 2);

try {
  advance([".?"]);
} catch (error) {
  if (!(error instanceof Error)) throw error;
  console.log(error.message);
}
