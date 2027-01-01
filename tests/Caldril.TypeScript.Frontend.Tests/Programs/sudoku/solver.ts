import { isValidPlacement, type Grid } from "./board.ts";

export interface SolveResult {
  solved: boolean;
  grid: Grid;
  guesses: number;
  backtracks: number;
}

function candidates(grid: Grid, row: number, col: number): number[] {
  const options: number[] = [];
  for (let value = 1; value <= 9; value++) {
    if (isValidPlacement(grid, row, col, value)) {
      options.push(value);
    }
  }
  return options;
}

// Depth-first search that always fills the empty cell with the fewest candidates.
export function solve(puzzle: Grid): SolveResult {
  const grid = puzzle.map((row) => row.slice());
  let guesses = 0;
  let backtracks = 0;

  const search = (): boolean => {
    let bestRow = -1;
    let bestCol = -1;
    let bestOptions: number[] = [];
    for (let row = 0; row < 9; row++) {
      for (let col = 0; col < 9; col++) {
        if (grid[row][col] !== 0) {
          continue;
        }
        const options = candidates(grid, row, col);
        if (options.length === 0) {
          return false;
        }
        if (bestRow < 0 || options.length < bestOptions.length) {
          bestRow = row;
          bestCol = col;
          bestOptions = options;
        }
      }
    }
    if (bestRow < 0) {
      return true;
    }
    for (const value of bestOptions) {
      grid[bestRow][bestCol] = value;
      guesses++;
      if (search()) {
        return true;
      }
      backtracks++;
    }
    grid[bestRow][bestCol] = 0;
    return false;
  };

  const solved = search();
  return { solved, grid, guesses, backtracks };
}
