import { Lcg, World } from "./world.ts";
import type { Census } from "./world.ts";

function bar(value: number, scale: number): string {
  return "#".repeat(Math.round(value / scale));
}

function line(census: Census): string {
  return (
    "t=" +
    String(census.tick).padStart(2, "0") +
    " grass " +
    String(census.grass).padStart(3) +
    " rabbits " +
    String(census.rabbits).padStart(3) +
    " foxes " +
    String(census.foxes).padStart(2) +
    " | born " +
    String(census.births).padStart(2) +
    " eaten " +
    String(census.eaten).padStart(2) +
    " starved " +
    String(census.starved).padStart(2) +
    " aged " +
    String(census.oldAge).padStart(2) +
    " " +
    bar(census.rabbits, 4)
  );
}

function simulate(title: string, seed: number, rabbits: number, foxes: number, ticks: number, every: number): void {
  console.log("== " + title);
  const world = new World(16, 8, seed);
  world.populate("rabbit", rabbits);
  world.populate("fox", foxes);
  console.log("start: grass " + String(world.grassCount()) + " of " + String(world.width * world.height));
  let peakRabbits = rabbits;
  let peakFoxes = foxes;
  let totalBirths = 0;
  let totalEaten = 0;
  let extinctAt = 0;
  for (let i = 0; i < ticks; i++) {
    const census = world.step();
    peakRabbits = Math.max(peakRabbits, census.rabbits);
    peakFoxes = Math.max(peakFoxes, census.foxes);
    totalBirths += census.births;
    totalEaten += census.eaten;
    if (census.tick % every === 0) {
      console.log(line(census));
    }
    if (extinctAt === 0 && census.rabbits + census.foxes === 0) {
      extinctAt = census.tick;
    }
  }
  console.log(
    "peaks: " +
      String(peakRabbits) +
      " rabbits, " +
      String(peakFoxes) +
      " foxes; " +
      String(totalBirths) +
      " births, " +
      String(totalEaten) +
      " rabbits eaten",
  );
  console.log(
    "oldest rabbit " + String(world.oldest("rabbit")) + ", oldest fox " + String(world.oldest("fox")) +
      (extinctAt > 0 ? ", empty since t=" + String(extinctAt) : ""),
  );
  for (const row of world.render()) {
    console.log("  " + row);
  }
}

simulate("meadow with foxes", 12345, 24, 5, 40, 4);
simulate("rabbits alone", 12345, 24, 0, 24, 4);
simulate("foxes alone", 99, 0, 6, 6, 3);

const generator = new Lcg(1);
console.log("generator: " + [generator.next(), generator.next(), generator.next()].join(" "));
const deck = [1, 2, 3, 4, 5, 6, 7, 8];
new Lcg(7).shuffle(deck);
console.log("shuffle: " + deck.join(" "));
