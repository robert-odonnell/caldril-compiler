export type Grid = number[][];

export class BoardError extends Error {}

export function parseBoard(text: string): Grid {
  const digits = text.split("").filter((ch) => ch === "." || (ch >= "0" && ch <= "9"));
  if (digits.length !== 81) {
    throw new BoardError(`a board has 81 cells, this one has ${digits.length}`);
  }
  const grid: Grid = [];
  for (let row = 0; row < 9; row++) {
    grid.push(digits.slice(row * 9, row * 9 + 9).map((ch) => (ch === "." ? 0 : Number(ch))));
  }
  return grid;
}

export function formatBoard(grid: Grid): string {
  const lines: string[] = [];
  grid.forEach((row, r) => {
    if (r > 0 && r % 3 === 0) {
      lines.push("------+-------+------");
    }
    const cells = row.map((value) => (value === 0 ? "." : String(value)));
    lines.push(`${cells.slice(0, 3).join(" ")} | ${cells.slice(3, 6).join(" ")} | ${cells.slice(6).join(" ")}`);
  });
  return lines.join("\n");
}

export function isValidPlacement(grid: Grid, row: number, col: number, value: number): boolean {
  for (let i = 0; i < 9; i++) {
    if (grid[row][i] === value || grid[i][col] === value) {
      return false;
    }
  }
  const boxRow = row - (row % 3);
  const boxCol = col - (col % 3);
  for (let r = boxRow; r < boxRow + 3; r++) {
    for (let c = boxCol; c < boxCol + 3; c++) {
      if (grid[r][c] === value) {
        return false;
      }
    }
  }
  return true;
}

// The first given that repeats a digit in its row, column or box, as "r<row>c<col>=<digit>".
export function findConflict(grid: Grid): string | null {
  for (let row = 0; row < 9; row++) {
    for (let col = 0; col < 9; col++) {
      const value = grid[row][col];
      if (value === 0) {
        continue;
      }
      grid[row][col] = 0;
      const valid = isValidPlacement(grid, row, col, value);
      grid[row][col] = value;
      if (!valid) {
        return `r${row + 1}c${col + 1}=${value}`;
      }
    }
  }
  return null;
}

export function isSolved(grid: Grid): boolean {
  const groups: number[][] = [];
  for (let i = 0; i < 9; i++) {
    groups.push(grid[i]);
    groups.push(grid.map((row) => row[i]));
    const box: number[] = [];
    const r0 = Math.floor(i / 3) * 3;
    const c0 = (i % 3) * 3;
    for (let r = r0; r < r0 + 3; r++) {
      for (let c = c0; c < c0 + 3; c++) {
        box.push(grid[r][c]);
      }
    }
    groups.push(box);
  }
  return groups.every((group) => new Set(group).size === 9 && !group.includes(0));
}
