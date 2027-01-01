// Binomial coefficient, multiplying and dividing in an order that keeps every step an integer.
export function choose(n: number, k: number): number {
  if (k < 0 || k > n) {
    return 0;
  }
  let result = 1;
  for (let i = 1; i <= Math.min(k, n - k); i++) {
    result = (result * (n - i + 1)) / i;
  }
  return result;
}

// Calls `visit` with every subset of `size` items, in lexicographic order of positions, and returns
// how many there were. The array passed is reused between calls: a visitor that keeps it copies it.
export function forEachCombination<T>(
  items: ReadonlyArray<T>,
  size: number,
  visit: (combination: ReadonlyArray<T>) => void,
): number {
  const chosen: T[] = [];
  let visited = 0;
  function extend(from: number): void {
    if (chosen.length === size) {
      visit(chosen);
      visited += 1;
      return;
    }
    const last = items.length - (size - chosen.length);
    for (let i = from; i <= last; i++) {
      chosen.push(items[i]);
      extend(i + 1);
      chosen.pop();
    }
  }
  extend(0);
  return visited;
}
