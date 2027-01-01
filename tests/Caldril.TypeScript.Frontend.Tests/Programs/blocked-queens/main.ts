interface Solutions {
  count: number;
  first: number[];
}

function solve(board: string[]): Solutions {
  const n = board.length;
  const columns = new Set<number>();
  const rising = new Set<number>();
  const falling = new Set<number>();
  const chosen: number[] = [];
  const result: Solutions = { count: 0, first: [] };

  function visit(row: number): void {
    if (row === n) {
      if (result.count === 0) result.first = [...chosen];
      result.count++;
      return;
    }
    const line = board.at(row);
    if (line === undefined) throw new RangeError("Missing row");
    for (let col = 0; col < n; col++) {
      if (line.charAt(col) === "#") continue;
      const up = row + col;
      const down = row - col;
      if (columns.has(col) || rising.has(up) || falling.has(down)) {
        continue;
      }
      columns.add(col);
      rising.add(up);
      falling.add(down);
      chosen.push(col);
      visit(row + 1);
      chosen.pop();
      columns.delete(col);
      rising.delete(up);
      falling.delete(down);
    }
  }

  for (const line of board) {
    if (line.length !== n) throw new Error("expected a square board");
  }
  visit(0);
  return result;
}

function show(label: string, board: string[]): void {
  const { count, first } = solve(board);
  console.log(`${label}: ${count} solutions`);
  if (count === 0) return;
  for (let row = 0; row < board.length; row++) {
    const col = first.at(row);
    if (col === undefined) throw new Error("Incomplete solution");
    const line = board[row];
    console.log(line.slice(0, col) + "Q" + line.slice(col + 1));
  }
}

show("four", [
  "....",
  "....",
  "....",
  "....",
]);
show("corner closed", [
  "#....",
  ".....",
  ".....",
  ".....",
  ".....",
]);
show("single opening", [
  "#.##",
  "....",
  "....",
  "....",
]);
show("closed row", [
  "....",
  "....",
  "####",
  "....",
]);
show("six", new Array<string>(6).fill("......"));
