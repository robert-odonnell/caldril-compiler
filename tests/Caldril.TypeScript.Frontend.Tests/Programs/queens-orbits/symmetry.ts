export type Board = readonly number[];
type Transform = (row: number, col: number, size: number) => [number, number];

const transforms: Transform[] = [
  (r, c, n) => [r, c],
  (r, c, n) => [c, n - 1 - r],
  (r, c, n) => [n - 1 - r, n - 1 - c],
  (r, c, n) => [n - 1 - c, r],
  (r, c, n) => [r, n - 1 - c],
  (r, c, n) => [n - 1 - c, n - 1 - r],
  (r, c, n) => [n - 1 - r, c],
  (r, c, n) => [c, r],
];
// A symmetry belongs to this puzzle only if it maps its obstacles onto themselves.
export function symmetries(mask: readonly string[]): Transform[] {
  const n = mask.length;
  return transforms.filter((t) => {
    for (let r = 0; r < n; r++) {
      for (let c = 0; c < n; c++) {
        const [y, x] = t(r, c, n);
        if (mask[r][c] !== mask[y][x]) return false;
      }
    }
    return true;
  });
}

export function orbit(board: Board, group: Transform[]): Set<string> {
  const keys = new Set<string>();
  for (const transform of group) {
    const image = new Array<number>(board.length).fill(0);
    for (const [r, c] of board.entries()) {
      const [y, x] = transform(r, c, board.length);
      image[y] = x;
    }
    keys.add(image.join(","));
  }
  return keys;
}
