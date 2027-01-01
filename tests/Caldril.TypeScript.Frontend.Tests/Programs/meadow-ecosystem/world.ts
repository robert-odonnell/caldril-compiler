export class Lcg {
  private state: number;

  constructor(seed: number) {
    this.state = seed >>> 0;
  }

  // Numerical Recipes' 32-bit generator; Math.imul keeps the product in 32 bits.
  next(): number {
    this.state = (Math.imul(this.state, 1664525) + 1013904223) >>> 0;
    return this.state;
  }

  below(limit: number): number {
    return Math.floor((this.next() / 4294967296) * limit);
  }

  shuffle<T>(items: T[]): void {
    for (let i = items.length - 1; i > 0; i--) {
      const j = this.below(i + 1);
      const held = items[i];
      items[i] = items[j];
      items[j] = held;
    }
  }
}

export type Species = "rabbit" | "fox";

export interface Animal {
  readonly id: number;
  readonly species: Species;
  x: number;
  y: number;
  energy: number;
  age: number;
  alive: boolean;
}

export interface SpeciesRules {
  readonly moveCost: number;
  readonly breedAt: number;
  readonly maxAge: number;
  readonly startEnergy: number;
}

export const RULES: Record<Species, SpeciesRules> = {
  rabbit: { moveCost: 1, breedAt: 8, maxAge: 14, startEnergy: 4 },
  fox: { moveCost: 2, breedAt: 16, maxAge: 22, startEnergy: 9 },
};

export interface Census {
  readonly tick: number;
  readonly grass: number;
  readonly rabbits: number;
  readonly foxes: number;
  readonly births: number;
  readonly starved: number;
  readonly eaten: number;
  readonly oldAge: number;
}

const GRASS_REGROWTH = 4;
const GRASS_ENERGY = 3;
const RABBIT_ENERGY = 7;

export class World {
  readonly width: number;
  readonly height: number;
  // Ticks until the grass on a cell is back; 0 means grown.
  private readonly grass: number[][];
  private animals: Animal[] = [];
  private readonly random: Lcg;
  private nextId = 1;
  private tick = 0;

  constructor(width: number, height: number, seed: number) {
    this.width = width;
    this.height = height;
    this.random = new Lcg(seed);
    this.grass = [];
    for (let y = 0; y < height; y++) {
      const row: number[] = [];
      for (let x = 0; x < width; x++) {
        row.push(this.random.below(3) === 0 ? this.random.below(GRASS_REGROWTH) + 1 : 0);
      }
      this.grass.push(row);
    }
  }

  populate(species: Species, count: number): void {
    for (let i = 0; i < count; i++) {
      this.animals.push({
        id: this.nextId++,
        species,
        x: this.random.below(this.width),
        y: this.random.below(this.height),
        energy: RULES[species].startEnergy,
        age: 0,
        alive: true,
      });
    }
  }

  private wrap(value: number, size: number): number {
    return ((value % size) + size) % size;
  }

  private move(animal: Animal): void {
    const direction = this.random.below(4);
    const dx = direction === 0 ? 1 : direction === 1 ? -1 : 0;
    const dy = direction === 2 ? 1 : direction === 3 ? -1 : 0;
    animal.x = this.wrap(animal.x + dx, this.width);
    animal.y = this.wrap(animal.y + dy, this.height);
    animal.energy -= RULES[animal.species].moveCost;
  }

  private rabbitAt(x: number, y: number): Animal | undefined {
    return this.animals.find((a) => a.alive && a.species === "rabbit" && a.x === x && a.y === y);
  }

  step(): Census {
    this.tick++;
    let births = 0;
    let starved = 0;
    let eaten = 0;
    let oldAge = 0;

    for (let y = 0; y < this.height; y++) {
      for (let x = 0; x < this.width; x++) {
        if (this.grass[y][x] > 0) {
          this.grass[y][x]--;
        }
      }
    }

    const order = this.animals.slice();
    this.random.shuffle(order);
    const newborn: Animal[] = [];
    for (const animal of order) {
      if (!animal.alive) {
        continue;
      }
      const rules = RULES[animal.species];
      this.move(animal);
      animal.age++;
      if (animal.species === "rabbit") {
        if (this.grass[animal.y][animal.x] === 0) {
          this.grass[animal.y][animal.x] = GRASS_REGROWTH;
          animal.energy += GRASS_ENERGY;
        }
      } else {
        const prey = this.rabbitAt(animal.x, animal.y);
        if (prey !== undefined) {
          prey.alive = false;
          eaten++;
          animal.energy += RABBIT_ENERGY;
        }
      }
      if (animal.energy <= 0) {
        animal.alive = false;
        starved++;
        continue;
      }
      if (animal.age > rules.maxAge) {
        animal.alive = false;
        oldAge++;
        continue;
      }
      if (animal.energy >= rules.breedAt) {
        const share = Math.floor(animal.energy / 2);
        animal.energy -= share;
        newborn.push({
          id: this.nextId++,
          species: animal.species,
          x: animal.x,
          y: animal.y,
          energy: share,
          age: 0,
          alive: true,
        });
        births++;
      }
    }
    this.animals = this.animals.filter((a) => a.alive).concat(newborn);
    return {
      tick: this.tick,
      grass: this.grassCount(),
      rabbits: this.count("rabbit"),
      foxes: this.count("fox"),
      births,
      starved,
      eaten,
      oldAge,
    };
  }

  grassCount(): number {
    let grown = 0;
    for (const row of this.grass) {
      for (const cell of row) {
        if (cell === 0) {
          grown++;
        }
      }
    }
    return grown;
  }

  count(species: Species): number {
    return this.animals.filter((a) => a.species === species).length;
  }

  oldest(species: Species): number {
    let age = 0;
    for (const animal of this.animals) {
      if (animal.species === species && animal.age > age) {
        age = animal.age;
      }
    }
    return age;
  }

  render(): string[] {
    const rows: string[] = [];
    for (let y = 0; y < this.height; y++) {
      let row = "";
      for (let x = 0; x < this.width; x++) {
        const here = this.animals.filter((a) => a.x === x && a.y === y);
        if (here.some((a) => a.species === "fox")) {
          row += "F";
        } else if (here.length > 0) {
          row += here.length > 1 ? "R" : "r";
        } else {
          row += this.grass[y][x] === 0 ? "\"" : ".";
        }
      }
      rows.push(row);
    }
    return rows;
  }
}
