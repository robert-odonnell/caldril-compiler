import type { Board } from "./symmetry.ts";

interface Clue {
  row: number;
  col: number;
  remaining: number;
}
// Choose a queen from the target layout that eliminates the most remaining alternatives.
// Break ties in reading order so a puzzle prints the same instruction card on each run.
export function clueCard(target: Board, layouts: Board[]): Clue[] {
  let candidates = layouts.slice();
  const clues: Clue[] = [];
  const used = new Set<number>();
  while (candidates.length > 1) {
    let best: Clue | undefined;
    for (let row = 0; row < target.length; row++) {
      if (used.has(row)) continue;
      const col = target[row];
      const remaining = candidates.filter((board) => board[row] === col).length;
      if (best === undefined || remaining < best.remaining)
        best = { row, col, remaining };
    }
    if (best === undefined || best.remaining >= candidates.length)
      throw new Error("indistinguishable layouts");
    const picked = best;
    candidates = candidates.filter((b) => b[picked.row] === picked.col);
    clues.push(picked);
    used.add(picked.row);
  }
  return clues;
}

function square(row: number, col: number): string {
  return String.fromCodePoint(97 + col) + (row + 1);
}

function matches(board: Board, clues: Clue[]): boolean {
  return clues.every((clue) => board[clue.row] === clue.col);
}

export function reviewCard(
  label: string,
  boards: Board[],
  target: Board,
): void {
  const clues = clueCard(target, boards);
  const survivors = boards.filter((b) => matches(b, clues));
  if (survivors.length !== 1) throw new Error("ambiguous card");
  console.log(`${label}: ${boards.length} placements, ${clues.length} clues`);
  for (const c of clues) {
    const without = clues.filter((other) => other !== c);
    const alternatives = boards.filter((b) => matches(b, without));
    console.log(
      `  ${square(c.row, c.col)} leaves ${c.remaining}; removing it from the card leaves ${alternatives.length}`,
    );
  }
  const ranks = target.map((col, row) => square(row, col));
  console.log("  solution " + ranks.join(" "));
}
