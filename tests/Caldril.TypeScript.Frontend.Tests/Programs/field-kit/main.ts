interface Instrument {
  name: string;
  weight: number;
  value: number;
}

interface Packing {
  value: number;
  weight: number;
  names: string[];
}

function pack(items: readonly Instrument[], capacity: number): Packing {
  const best: number[][] = [new Array<number>(capacity + 1).fill(0)];
  for (const { weight, value } of items) {
    const previous = best[best.length - 1];
    const next = [...previous];
    for (let room = weight; room <= capacity; room++) {
      next[room] = Math.max(previous[room], value + previous[room - weight]);
    }
    best.push(next);
  }

  const names: string[] = [];
  let remaining = capacity;
  for (let row = items.length; row > 0; row--) {
    if (best[row][remaining] === best[row - 1][remaining]) {
      continue;
    }
    const item = items[row - 1];
    names.push(item.name);
    remaining -= item.weight;
  }
  return {
    value: best[items.length][capacity],
    weight: capacity - remaining,
    names: names.reverse(),
  };
}

const equipment: Instrument[] = [
  { name: "lens", weight: 2, value: 5 },
  { name: "meter", weight: 4, value: 8 },
  { name: "lamp", weight: 3, value: 6 },
  { name: "radio", weight: 5, value: 12 },
  { name: "scope", weight: 6, value: 14 },
  { name: "log", weight: 1, value: 2 },
];

function describe(capacity: number, result: Packing): string {
  const kit = result.names.length === 0 ? "empty" : result.names.join(", ");
  const free = capacity - result.weight;
  return `${capacity} kg: ${kit} (${result.value} points, ${free} kg free)`;
}

for (const capacity of [0, 1, 2, 3, 4, 7, 8, 9, 12, 21, 25]) {
  console.log(describe(capacity, pack(equipment, capacity)));
}

// When a team has already packed one instrument, optimise the remaining shelf.
function withRequired(name: string, capacity: number): Packing {
  const required = equipment.find(item => item.name === name);
  if (required === undefined || required.weight > capacity) {
    throw new Error(`cannot pack ${name}`);
  }
  const others = equipment.filter(item => item.name !== name);
  const extra = pack(others, capacity - required.weight);
  return {
    names: [required.name, ...extra.names],
    value: required.value + extra.value,
    weight: required.weight + extra.weight,
  };
}

for (const name of ["meter", "scope", "lamp", "tripod"]) {
  try {
    console.log(`require ${name}: ${describe(8, withRequired(name, 8))}`);
  } catch (error) {
    if (!(error instanceof Error)) throw error;
    console.log(error.message);
  }
}
