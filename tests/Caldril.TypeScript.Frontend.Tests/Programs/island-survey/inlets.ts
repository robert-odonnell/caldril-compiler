type Point = readonly [number, number];

interface Pool {
  area: number;
  volume: number;
  outlets: number;
}
// Water cells connected to the boundary drain to the sea. Other water cells form lakes.
export function waterBodies(rows: string[], water: number): Pool[] {
  const width = rows[0].length,
    height = rows.length;
  const seen = new Set<number>();
  const pools: Pool[] = [];
  const wet = (x: number, y: number) => Number(rows[y][x]) <= water;
  for (let y = 0; y < height; y++) {
    for (let x = 0; x < width; x++) {
      if (seen.has(y * width + x) || !wet(x, y)) continue;
      const pool = { area: 0, volume: 0, outlets: 0 };
      const stack: Point[] = [[x, y]];
      seen.add(y * width + x);
      while (stack.length > 0) {
        const [cx, cy] = stack.pop()!;
        pool.area++;
        pool.volume += water - Number(rows[cy][cx]);
        const neighbours: Point[] = [
          [cx - 1, cy],
          [cx + 1, cy],
          [cx, cy - 1],
          [cx, cy + 1],
        ];
        for (const [nx, ny] of neighbours) {
          if (nx < 0 || nx >= width || ny < 0 || ny >= height) {
            pool.outlets++;
            continue;
          }
          const key = ny * width + nx;
          if (!seen.has(key) && wet(nx, ny)) {
            seen.add(key);
            stack.push([nx, ny]);
          }
        }
      }
      pools.push(pool);
    }
  }
  return pools.sort((a, b) => b.volume - a.volume);
}

export function traceBasin(rows: string[], levels: number[]): void {
  let previous = 0;
  for (const level of levels) {
    const pools = waterBodies(rows, level);
    const lakes = pools.filter((p) => p.outlets === 0);
    const sea = pools.filter((p) => p.outlets > 0);
    const capacity = lakes.reduce((n, p) => n + p.volume, 0);
    console.log(
      `tide ${level}: ${lakes.length} lakes, enclosed volume ${capacity}, change ${capacity - previous}`,
    );
    for (const lake of lakes)
      console.log(`  lake ${lake.area} cells, volume ${lake.volume}`);
    console.log(
      "  coastal water: " + sea.reduce((n, p) => n + p.area, 0) + " cells",
    );
    previous = capacity;
  }
}
