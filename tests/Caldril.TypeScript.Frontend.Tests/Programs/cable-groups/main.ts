import { CableGroups } from "./groups.ts";

const patch = new CableGroups(10);
const cables: [number, number][] = [
  [2, 3],
  [4, 5],
  [4, 6],
  [2, 5],
  [3, 6],
  [0, 1],
  [7, 8],
  [1, 7],
  [8, 8],
];

for (const [left, right] of cables) {
  const joined = patch.connect(left, right);
  const status = joined ? "linked" : "already linked";
  console.log(`${left}-${right} ${status}, circuit size ${patch.sizeOf(left)}`);
}

for (const circuit of patch.circuits()) {
  console.log(`circuit: ${circuit.join(", ")}`);
}

try {
  patch.connect(1, 10);
} catch (error) {
  if (!(error instanceof Error)) throw error;
  console.log(error.message);
}
