import { World, CONWAY, HIGHLIFE, type Rule } from "./life.ts";
import { DisjointSets } from "./groups.ts";
// Measure connected components in the rectangular observation window, including when simulation wraps.
function components(world: World): number[] {
  const groups = new DisjointSets(world.width * world.height);
  for (let y = 0; y < world.height; y++) {
    for (let x = 0; x < world.width; x++) {
      if (!world.isAlive(x, y)) continue;
      const here = y * world.width + x;
      if (x > 0 && world.isAlive(x - 1, y)) groups.connect(here, here - 1);
      if (y > 0 && world.isAlive(x, y - 1))
        groups.connect(here, here - world.width);
    }
  }
  return groups
    .components()
    .filter((ids) =>
      world.isAlive(ids[0] % world.width, Math.floor(ids[0] / world.width)),
    )
    .map((ids) => ids.length)
    .sort((a, b) => b - a);
}

function footprint(world: World): string {
  let minX = world.width,
    maxX = -1,
    minY = world.height,
    maxY = -1;
  for (let y = 0; y < world.height; y++) {
    for (let x = 0; x < world.width; x++) {
      if (!world.isAlive(x, y)) continue;
      minX = Math.min(minX, x);
      minY = Math.min(minY, y);
      maxX = Math.max(maxX, x);
      maxY = Math.max(maxY, y);
    }
  }
  if (maxX < 0) return "empty";
  return `${maxX - minX + 1}x${maxY - minY + 1} at ${minX},${minY}`;
}

function transitions(before: string, after: string): [number, number] {
  let births = 0,
    deaths = 0;
  for (let i = 0; i < before.length; i++) {
    if (before[i] === "0" && after[i] === "1") births++;
    if (before[i] === "1" && after[i] === "0") deaths++;
  }
  return [births, deaths];
}

function observe(
  name: string,
  seed: string,
  rule: Rule,
  wrap: boolean,
  steps: number,
): void {
  const world = World.parse(seed, 9, 7, rule, wrap);
  const seen = new Map<string, number>();
  let previous = world.fingerprint();
  console.log(name);
  for (let generation = 0; generation <= steps; generation++) {
    const current = world.fingerprint();
    const earlier = seen.get(current);
    const [births, deaths] = transitions(previous, current);
    const parts = components(world);
    if (generation % 5 === 0) console.log("footprint " + footprint(world));
    if (parts.reduce((n, k) => n + k, 0) !== world.population())
      throw new Error("census mismatch");
    console.log(
      `${generation}: ${world.population()} live +${births}/-${deaths}, colonies ${parts.join("+")}`,
    );
    if (earlier !== undefined) {
      console.log(`period ${generation - earlier} starts at ${earlier}`);
      break;
    }
    seen.set(current, generation);
    previous = current;
    world.step();
  }
}

const glider = ".#.\n..#\n###",
  seed = ".###\n#..#\n#...\n#...";

observe("glider, torus", glider, CONWAY, true, 9);
observe("glider, window", glider, CONWAY, false, 9);
observe("replicator", seed, HIGHLIFE, true, 10);
observe("oscillator", ".....\n.###.", CONWAY, false, 5);
