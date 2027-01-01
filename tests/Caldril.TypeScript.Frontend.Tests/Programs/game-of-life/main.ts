import { World, HIGHLIFE } from "./life.ts";

const glider = World.parse(
  `
.#.
..#
###
`,
  8,
  6,
);
for (let i = 0; i <= 4; i++) {
  if (i > 0) {
    glider.step();
  }
  console.log(`glider generation ${glider.generation}, population ${glider.population()}`);
  console.log(glider.render());
}

const blinker = World.parse("###", 5, 5, undefined, false);
blinker.set(0, 0, false);
const states: string[] = [];
for (let i = 0; i < 4; i++) {
  states.push(blinker.population() + (blinker.isAlive(1, 0) ? "h" : "v"));
  blinker.step();
}
console.log(`blinker without wrap: ${states.join(" ")}`);

function findPeriod(world: World, limit: number): number | null {
  const seen = new Map<string, number>();
  for (let i = 0; i < limit; i++) {
    const key = world.fingerprint();
    const first = seen.get(key);
    if (first !== undefined) {
      return world.generation - first;
    }
    seen.set(key, world.generation);
    world.step();
  }
  return null;
}

const toad = World.parse(
  `
......
......
..###.
.###..
......
......
`,
  6,
  6,
);
console.log(`toad period: ${findPeriod(toad, 20)}`);

const block = World.parse("##\n##", 4, 4);
console.log(`block period: ${findPeriod(block, 5)}`);

const pentomino = World.parse(".##\n##.\n.#.", 16, 16);
const populations: number[] = [];
for (let i = 0; i < 30; i++) {
  pentomino.step();
  if (i % 5 === 4) {
    populations.push(pentomino.population());
  }
}
console.log(`r-pentomino on a 16x16 torus, every 5 generations: ${populations.join(" ")}`);

const replicator = World.parse(".###\n#..#\n#...\n#...", 12, 12, HIGHLIFE);
const sizes: number[] = [];
for (let i = 0; i < 12; i++) {
  replicator.step();
  sizes.push(replicator.population());
}
console.log(`highlife replicator populations: ${sizes.join(",")}`);
