import { SparseMatrix } from "./matrix.ts";
import { Graph } from "./graph.ts";
import { topologicalSort } from "./topology.ts";

interface Part {
  code: string;
  stock: number;
  children: readonly [string, number][];
}

class Bill {
  private codes: string[];
  private stock: number[];
  private order: string[];
  private usage: SparseMatrix;
  constructor(parts: Part[]) {
    this.codes = parts.map((p) => p.code);
    this.stock = parts.map((p) => p.stock);
    this.usage = new SparseMatrix(parts.length, parts.length);
    const graph = new Graph(true);
    for (const [i, part] of parts.entries()) {
      graph.addNode(part.code);
      for (const [child, n] of part.children) {
        const j = this.codes.indexOf(child);
        if (j < 0 || n <= 0) throw new Error("invalid bill at " + part.code);
        graph.addEdge(part.code, child);
        this.usage.set(j, i, n);
      }
    }
    this.order = topologicalSort(graph);
  }
  plan(request: Map<string, number>): void {
    const need = this.codes.map((code) => request.get(code) ?? 0);
    for (const code of this.order) {
      const index = this.codes.indexOf(code),
        gross = need[index];
      const used = Math.min(gross, this.stock[index]);
      const build = gross - used;
      const batch = this.codes.map((_, i) => (i === index ? build : 0));
      const extra = this.usage.apply(batch);
      for (let i = 0; i < need.length; i++) need[i] += extra[i];
      console.log(`${code}: gross ${gross}, stores ${used}, make/buy ${build}`);
    }
  }
  parents(code: string): string[] {
    const selector = this.codes.map((c) => (c === code ? 1 : 0));
    const quantities = this.usage.transpose().apply(selector);
    return this.codes.filter((_, i) => quantities[i] > 0);
  }
}

const parts: Part[] = [
  {
    code: "cart",
    stock: 0,
    children: [
      ["frame", 1],
      ["axle", 2],
    ],
  },
  {
    code: "trailer",
    stock: 1,
    children: [
      ["frame", 1],
      ["axle", 1],
      ["hitch", 1],
    ],
  },
  {
    code: "frame",
    stock: 2,
    children: [
      ["tube", 4],
      ["bolt", 8],
    ],
  },
  {
    code: "axle",
    stock: 3,
    children: [
      ["wheel", 2],
      ["bolt", 2],
    ],
  },
  {
    code: "wheel",
    stock: 5,
    children: [
      ["rim", 1],
      ["spoke", 12],
    ],
  },
  { code: "hitch", stock: 0, children: [["bolt", 3]] },
  { code: "tube", stock: 2, children: [] },
  { code: "bolt", stock: 20, children: [] },
  { code: "rim", stock: 1, children: [] },
  { code: "spoke", stock: 50, children: [] },
];
const bill = new Bill(parts);

for (const code of ["bolt", "wheel", "cart"])
  console.log(code + " used by [" + bill.parents(code).join(",") + "]");

bill.plan(
  new Map([
    ["cart", 3],
    ["trailer", 2],
  ]),
);
bill.plan(
  new Map([
    ["cart", 1],
    ["wheel", 4],
  ]),
);

try {
  new Bill([
    ...parts,
    { code: "prototype", stock: 0, children: [["bracket", 2]] },
  ]);
} catch (error) {
  if (!(error instanceof Error)) throw error;
  console.log("prototype rejected: " + error.message);
}
