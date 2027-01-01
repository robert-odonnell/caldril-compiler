interface Correction {
  cost: number;
  steps: string[];
}

function correct(source: string, target: string): Correction {
  const costs: number[][] = [];
  for (let i = 0; i <= source.length; i++) {
    const row: number[] = [];
    for (let j = 0; j <= target.length; j++) {
      if (i === 0 || j === 0) {
        row.push(i + j);
      } else {
        const same = source[i - 1] === target[j - 1];
        row.push(Math.min(
          costs[i - 1][j] + 1,
          row[j - 1] + 1,
          costs[i - 1][j - 1] + (same ? 0 : 1),
        ));
      }
    }
    costs.push(row);
  }

  const steps: string[] = [];
  let i = source.length;
  let j = target.length;
  while (i > 0 || j > 0) {
    if (i > 0 && j > 0) {
      const before = source[i - 1];
      const after = target[j - 1];
      if (before === after) {
        i--;
        j--;
        continue;
      }
      if (costs[i][j] === costs[i - 1][j - 1] + 1) {
        steps.push(`change ${before} to ${after} at source ${i}`);
        i--;
        j--;
        continue;
      }
    }
    if (i > 0 && costs[i][j] === costs[i - 1][j] + 1) {
      steps.push(`drop ${source[i - 1]} at source ${i}`);
      i--;
    } else {
      steps.push(`insert ${target[j - 1]} after source ${i}`);
      j--;
    }
  }

  return {
    cost: costs[source.length][target.length],
    steps: steps.reverse(),
  };
}

const pairs: [string, string][] = [
  ["kitten", "sitting"],
  ["colour", "color"],
  ["form", "from"],
  ["", "in"],
  ["at", ""],
  ["same", "same"],
  ["bake", "brake"],
  ["letter", "better"],
];

let total = 0;
for (const [source, target] of pairs) {
  const { cost, steps } = correct(source, target);
  console.log(`[${source}] -> [${target}]: ${cost}`);
  for (const step of steps) {
    console.log(`  ${step}`);
  }
  if (steps.length !== cost) throw new Error("incomplete edit script");
  total += cost;
}
console.log(`total edits ${total}`);
