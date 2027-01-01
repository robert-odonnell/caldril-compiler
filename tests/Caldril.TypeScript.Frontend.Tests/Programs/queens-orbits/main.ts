import { reviewCard } from "./clues.ts";
import { orbit, symmetries, type Board } from "./symmetry.ts";

interface Census {
  solutions: number;
  classes: Map<string, number>;
  tried: number[];
}

function enumerate(mask: string[], accept: (board: Board) => void): number[] {
  const n = mask.length;
  if (n === 0 || mask.some((row) => row.length !== n))
    throw new Error("board must be square");
  const columns = new Set<number>();
  const slash = new Set<number>();
  const backslash = new Set<number>();
  const queens: number[] = [];
  const attempts = new Array<number>(n).fill(0);
  function place(row: number): void {
    if (row === n) {
      accept(queens);
      return;
    }
    for (let col = 0; col < n; col++) {
      if (mask[row][col] === "#") continue;
      attempts[row]++;
      const a = row - col,
        b = row + col;
      if (columns.has(col) || slash.has(a) || backslash.has(b)) continue;
      columns.add(col);
      slash.add(a);
      backslash.add(b);
      queens.push(col);
      place(row + 1);
      queens.pop();
      backslash.delete(b);
      slash.delete(a);
      columns.delete(col);
    }
  }
  place(0);
  return attempts;
}

function census(mask: string[]): Census {
  const group = symmetries(mask);
  const classes = new Map<string, number>();
  let solutions = 0;
  const tried = enumerate(mask, (board) => {
    const keys = orbit(board, group);
    const representative = [...keys].sort()[0];
    classes.set(representative, keys.size);
    solutions++;
  });
  const members = [...classes.values()].reduce((n, count) => n + count, 0);
  if (members !== solutions) throw new Error("incomplete symmetry partition");
  return { solutions, classes, tried };
}

function printBoard(mask: string[], representative: string): void {
  const cols = representative.split(",").map(Number);
  for (const [r, line] of mask.entries())
    console.log(line.slice(0, cols[r]) + "Q" + line.slice(cols[r] + 1));
}

function report(label: string, mask: string[], preview: boolean): void {
  const { solutions, classes, tried } = census(mask);
  const sizes = new Map<number, number>();
  for (const count of classes.values())
    sizes.set(count, (sizes.get(count) ?? 0) + 1);
  console.log(`${label}: ${solutions} placements, ${classes.size} orbits`);
  console.log("  row attempts: " + tried.join(" "));
  console.log(
    "  orbit histogram: [" +
      [...sizes]
        .sort(([a], [b]) => a - b)
        .map(([size, n]) => size + "x" + n)
        .join(" ") +
      "]",
  );
  const first = [...classes.keys()].sort().at(0);
  if (preview && first !== undefined) printBoard(mask, first);
}

const puzzles: { label: string; mask: string[]; preview: boolean }[] = [
  { label: "four", mask: ["....", "....", "....", "...."], preview: true },
  {
    label: "corners",
    mask: ["#...#", ".....", ".....", ".....", "#...#"],
    preview: true,
  },
  {
    label: "side entrance",
    mask: [".#....", "......", "......", "......", "......", "......"],
    preview: true,
  },
  {
    label: "broken diagonal",
    mask: ["#....", ".....", "..#..", ".....", "....#"],
    preview: false,
  },
  {
    label: "closed rank",
    mask: ["....", "####", "....", "...."],
    preview: false,
  },
  {
    label: "classic eight",
    mask: new Array<string>(8).fill("........"),
    preview: true,
  },
];

for (const puzzle of puzzles) report(puzzle.label, puzzle.mask, puzzle.preview);

function designCards(mask: string[], label: string): void {
  const boards: Board[] = [];
  enumerate(mask, (queens) => boards.push([...queens]));
  if (boards.length === 0) {
    console.log("no playable card");
    return;
  }
  // Pick a central and an extreme layout for two difficulty levels.
  const n = mask.length,
    centre = (n - 1) / 2;
  const displacement = (board: Board): number =>
    board.reduce(
      (sum, col, row) => sum + Math.abs(row - centre) * Math.abs(col - centre),
      0,
    );
  const ordered = boards
    .slice()
    .sort((a, b) => displacement(a) - displacement(b));
  reviewCard(label + " near", boards, ordered[0]);
  reviewCard(label + " far", boards, ordered[ordered.length - 1]);
}

designCards(
  ["......", "......", "......", "......", "......", "......"],
  "six",
);
designCards([".....", ".#...", ".....", ".....", "....."], "asymmetric");

function criticalSquares(mask: string[]): void {
  const frequencies = mask.map((line) =>
    new Array<number>(line.length).fill(0),
  );
  let total = 0;
  enumerate(mask, (board) => {
    total++;
    for (const [row, col] of board.entries()) frequencies[row][col]++;
  });
  const compulsory: string[] = [];
  const unused: string[] = [];
  for (const [row, counts] of frequencies.entries()) {
    for (const [col, count] of counts.entries()) {
      if (mask[row][col] === "#") continue;
      const square = String.fromCodePoint(97 + col) + (row + 1);
      if (total > 0 && count === total) compulsory.push(square);
      if (count === 0) unused.push(square);
    }
  }
  console.log(
    `forced [${compulsory.join(",")}] never used [${unused.join(",")}]`,
  );
}

criticalSquares(["#.##", "....", "....", "...."]);
