function grid(rows: number, cols: number, fill: number): number[][] {
  return Array.from({ length: rows }, () => new Array<number>(cols).fill(fill));
}

function row(table: number[][], i: number): number[] {
  const values = table.at(i);
  if (i < 0 || values === undefined) throw new RangeError("missing row");
  return values;
}

function at(values: number[], i: number): number {
  const value = values.at(i);
  if (i < 0 || value === undefined) throw new RangeError("missing value");
  return value;
}

function cell(table: number[][], i: number, j: number): number {
  return at(row(table, i), j);
}

function put(values: number[], i: number, value: number): void {
  if (!Number.isInteger(i) || i < 0 || i >= values.length) throw new RangeError("missing position");
  values.splice(i, 1, value);
}

function fibonacci(n: number, memo = new Map<number, number>()): number {
  if (n <= 1) {
    return n;
  }
  const cached = memo.get(n);
  if (cached !== undefined) {
    return cached;
  }
  const value = fibonacci(n - 1, memo) + fibonacci(n - 2, memo);
  memo.set(n, value);
  return value;
}

function longestCommonSubsequence(a: string, b: string): string {
  const table = grid(a.length + 1, b.length + 1, 0);
  for (let i = 1; i <= a.length; i++) {
    for (let j = 1; j <= b.length; j++) {
      put(row(table, i), j, a.charAt(i - 1) === b.charAt(j - 1) ? cell(table, i - 1, j - 1) + 1 : Math.max(cell(table, i - 1, j), cell(table, i, j - 1)));
    }
  }
  let result = "";
  let i = a.length;
  let j = b.length;
  while (i > 0 && j > 0) {
    if (a.charAt(i - 1) === b.charAt(j - 1)) {
      result = a.charAt(i - 1) + result;
      i--;
      j--;
    } else if (cell(table, i - 1, j) >= cell(table, i, j - 1)) {
      i--;
    } else {
      j--;
    }
  }
  return result;
}

function editDistance(a: string, b: string): number {
  const dp = grid(a.length + 1, b.length + 1, 0);
  for (let i = 0; i <= a.length; i++) put(row(dp, i), 0, i);
  for (let j = 0; j <= b.length; j++) put(row(dp, 0), j, j);
  for (let i = 1; i <= a.length; i++) {
    for (let j = 1; j <= b.length; j++) {
      const cost = a.charAt(i - 1) === b.charAt(j - 1) ? 0 : 1;
      put(row(dp, i), j, Math.min(cell(dp, i - 1, j) + 1, cell(dp, i, j - 1) + 1, cell(dp, i - 1, j - 1) + cost));
    }
  }
  return cell(dp, a.length, b.length);
}

interface Item {
  name: string;
  weight: number;
  value: number;
}

function knapsack(items: Item[], capacity: number): { value: number; chosen: string[] } {
  const best = grid(items.length + 1, capacity + 1, 0);
  for (let i = 1; i <= items.length; i++) {
    const item = items.at(i - 1);
    if (item === undefined) throw new Error("missing item");
    const { weight, value } = item;
    for (let w = 0; w <= capacity; w++) {
      put(row(best, i), w, cell(best, i - 1, w));
      if (weight <= w && cell(best, i - 1, w - weight) + value > cell(best, i, w)) {
        put(row(best, i), w, cell(best, i - 1, w - weight) + value);
      }
    }
  }
  const chosen: string[] = [];
  let w = capacity;
  for (let i = items.length; i > 0; i--) {
    if (cell(best, i, w) !== cell(best, i - 1, w)) {
      const item = items.at(i - 1);
      if (item === undefined) throw new Error("missing item");
      chosen.unshift(item.name);
      w -= item.weight;
    }
  }
  return { value: cell(best, items.length, capacity), chosen };
}

function minCoins(coins: number[], amount: number): number[] | null {
  const fewest = new Array<number>(amount + 1).fill(Infinity);
  const last = new Array<number>(amount + 1).fill(-1);
  put(fewest, 0, 0);
  for (let total = 1; total <= amount; total++) {
    for (const coin of coins) {
      if (coin <= total && at(fewest, total - coin) + 1 < at(fewest, total)) {
        put(fewest, total, at(fewest, total - coin) + 1);
        put(last, total, coin);
      }
    }
  }
  if (at(fewest, amount) === Infinity) {
    return null;
  }
  const used: number[] = [];
  for (let total = amount; total > 0; total -= at(last, total)) {
    used.push(at(last, total));
  }
  return used;
}

function countWays(coins: number[], amount: number): number {
  const ways = new Array<number>(amount + 1).fill(0);
  put(ways, 0, 1);
  for (const coin of coins) {
    for (let total = coin; total <= amount; total++) {
      put(ways, total, at(ways, total) + at(ways, total - coin));
    }
  }
  return at(ways, amount);
}

function longestIncreasing(values: number[]): number[] {
  const length = values.map(() => 1);
  const previous = values.map(() => -1);
  let bestEnd = 0;
  for (let i = 1; i < values.length; i++) {
    for (let j = 0; j < i; j++) {
      if (at(values, j) < at(values, i) && at(length, j) + 1 > at(length, i)) {
        put(length, i, at(length, j) + 1);
        put(previous, i, j);
      }
    }
    if (at(length, i) > at(length, bestEnd)) {
      bestEnd = i;
    }
  }
  const sequence: number[] = [];
  for (let i = bestEnd; i >= 0; i = at(previous, i)) {
    sequence.push(at(values, i));
  }
  return sequence.reverse();
}

function uniquePaths(rows: number, cols: number, blocked: Set<string>): number {
  const paths = grid(rows, cols, 0);
  for (let r = 0; r < rows; r++) {
    for (let c = 0; c < cols; c++) {
      if (blocked.has(`${r},${c}`)) {
        put(row(paths, r), c, 0);
      } else if (r === 0 && c === 0) {
        put(row(paths, r), c, 1);
      } else {
        put(row(paths, r), c, (r > 0 ? cell(paths, r - 1, c) : 0) + (c > 0 ? cell(paths, r, c - 1) : 0));
      }
    }
  }
  return cell(paths, rows - 1, cols - 1);
}

console.log(`fib(30) = ${fibonacci(30)}, fib(70) = ${fibonacci(70)}`);

const pairs: [string, string][] = [["ABCBDAB", "BDCABA"], ["dynamic", "programming"], ["kitten", "sitting"]];
for (const [a, b] of pairs) {
  console.log(`lcs(${a}, ${b}) = "${longestCommonSubsequence(a, b)}", edit distance ${editDistance(a, b)}`);
}

const items: Item[] = [
  { name: "tent", weight: 5, value: 60 },
  { name: "stove", weight: 3, value: 50 },
  { name: "camera", weight: 2, value: 70 },
  { name: "books", weight: 4, value: 30 },
  { name: "food", weight: 3, value: 80 },
];
for (const capacity of [5, 8, 12]) {
  const { value, chosen } = knapsack(items, capacity);
  console.log(`knapsack ${capacity}: value ${value} with ${chosen.join(", ")}`);
}

for (const amount of [11, 63, 7]) {
  const coins = [1, 5, 10, 25];
  const used = minCoins(coins, amount);
  console.log(`change for ${amount}: ${used === null ? "impossible" : used.join("+")} (${countWays(coins, amount)} ways)`);
}
const odd = minCoins([4, 6], 7);
console.log(`change for 7 with 4 and 6: ${odd === null ? "impossible" : odd.join("+")}`);

const series = [10, 9, 2, 5, 3, 7, 101, 18, 4, 19, 20];
console.log(`longest increasing in ${series.join(",")}: ${longestIncreasing(series).join(",")}`);
console.log(`grid paths 3x7: ${uniquePaths(3, 7, new Set())}, with obstacles: ${uniquePaths(4, 4, new Set(["1,1", "2,2"]))}`);
