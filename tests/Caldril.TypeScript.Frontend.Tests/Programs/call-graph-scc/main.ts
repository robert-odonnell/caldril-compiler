// Strongly connected components of a call graph (Tarjan), the condensation of the
// graph into a DAG of components, and what follows from it: which functions are
// mutually recursive, which are unreachable, and a safe bottom-up analysis order.

class Digraph {
  private readonly names: string[] = [];
  private readonly ids = new Map<string, number>();
  private readonly successors: number[][] = [];

  node(name: string): number {
    const known = this.ids.get(name);
    if (known !== undefined) {
      return known;
    }
    const id = this.names.length;
    this.names.push(name);
    this.ids.set(name, id);
    this.successors.push([]);
    return id;
  }

  edge(from: string, to: string): void {
    const source = this.node(from);
    const target = this.node(to);
    if (!this.successors[source].includes(target)) {
      this.successors[source].push(target);
    }
  }

  get size(): number {
    return this.names.length;
  }

  name(id: number): string {
    return this.names[id];
  }

  id(name: string): number {
    const id = this.ids.get(name);
    if (id === undefined) {
      throw new Error("no node named " + name);
    }
    return id;
  }

  out(id: number): readonly number[] {
    return this.successors[id];
  }

  edgeCount(): number {
    return this.successors.reduce((total, list) => total + list.length, 0);
  }

  reversed(): Digraph {
    const result = new Digraph();
    for (const name of this.names) {
      result.node(name);
    }
    this.successors.forEach((targets, source) => {
      for (const target of targets) {
        result.edge(this.names[target], this.names[source]);
      }
    });
    return result;
  }
}

interface Components {
  // The component of each node, numbered in the order Tarjan completes them: a
  // component is numbered before every component that can reach it.
  readonly componentOf: readonly number[];
  readonly members: readonly (readonly number[])[];
}

function tarjan(graph: Digraph): Components {
  const index = new Array<number>(graph.size).fill(-1);
  const lowLink = new Array<number>(graph.size).fill(0);
  const onStack = new Array<boolean>(graph.size).fill(false);
  const componentOf = new Array<number>(graph.size).fill(-1);
  const stack: number[] = [];
  const members: number[][] = [];
  let counter = 0;

  // An explicit stack of (node, next successor) pairs, so deep call chains cannot
  // exhaust the host's own call stack.
  for (let root = 0; root < graph.size; root++) {
    if (index[root] !== -1) {
      continue;
    }
    const work: { node: number; next: number }[] = [{ node: root, next: 0 }];
    index[root] = lowLink[root] = counter++;
    stack.push(root);
    onStack[root] = true;
    while (work.length > 0) {
      const frame = work[work.length - 1];
      const successors = graph.out(frame.node);
      if (frame.next < successors.length) {
        const target = successors[frame.next++];
        if (index[target] === -1) {
          index[target] = lowLink[target] = counter++;
          stack.push(target);
          onStack[target] = true;
          work.push({ node: target, next: 0 });
        } else if (onStack[target]) {
          lowLink[frame.node] = Math.min(lowLink[frame.node], index[target]);
        }
        continue;
      }
      work.pop();
      if (work.length > 0) {
        const parent = work[work.length - 1].node;
        lowLink[parent] = Math.min(lowLink[parent], lowLink[frame.node]);
      }
      if (lowLink[frame.node] === index[frame.node]) {
        const component: number[] = [];
        for (;;) {
          const member = stack.pop();
          if (member === undefined) {
            throw new Error("Tarjan stack ran out");
          }
          onStack[member] = false;
          componentOf[member] = members.length;
          component.push(member);
          if (member === frame.node) {
            break;
          }
        }
        component.sort((a, b) => a - b);
        members.push(component);
      }
    }
  }
  return { componentOf, members };
}

interface Condensation {
  readonly components: Components;
  readonly edges: readonly (readonly number[])[];
  readonly selfLoops: readonly boolean[];
}

function condense(graph: Digraph): Condensation {
  const components = tarjan(graph);
  const edges: number[][] = components.members.map(() => []);
  const selfLoops: boolean[] = components.members.map(() => false);
  for (let node = 0; node < graph.size; node++) {
    const from = components.componentOf[node];
    for (const target of graph.out(node)) {
      const to = components.componentOf[target];
      if (from === to) {
        if (node === target) {
          selfLoops[from] = true;
        }
      } else if (!edges[from].includes(to)) {
        edges[from].push(to);
      }
    }
  }
  for (const list of edges) {
    list.sort((a, b) => a - b);
  }
  return { components, edges, selfLoops };
}

function reachable(graph: Digraph, roots: readonly string[]): Set<number> {
  const seen = new Set<number>();
  const pending = roots.map((root) => graph.id(root));
  while (pending.length > 0) {
    const node = pending.pop();
    if (node === undefined || seen.has(node)) {
      continue;
    }
    seen.add(node);
    for (const target of graph.out(node)) {
      pending.push(target);
    }
  }
  return seen;
}

function label(graph: Digraph, nodes: readonly number[]): string {
  return nodes.map((node) => graph.name(node)).join(" ");
}

function report(title: string, calls: readonly (readonly [string, string])[], roots: readonly string[]): void {
  const graph = new Digraph();
  for (const [caller, callee] of calls) {
    graph.edge(caller, callee);
  }
  console.log("== " + title + ": " + String(graph.size) + " functions, " + String(graph.edgeCount()) + " calls");

  const { components, edges, selfLoops } = condense(graph);
  console.log("components: " + String(components.members.length));
  components.members.forEach((members, index) => {
    const recursive = members.length > 1 || selfLoops[index];
    if (recursive) {
      const kind = members.length > 1 ? "mutually recursive" : "self-recursive";
      console.log("  #" + String(index) + " " + kind + ": " + label(graph, members));
    }
  });

  // Tarjan numbers a callee's component before its callers', so ascending order is
  // a bottom-up order: every callee is analysed before the functions that call it.
  const order = components.members.map((members) => (members.length > 1 ? "{" + label(graph, members) + "}" : label(graph, members)));
  console.log("bottom-up: " + order.join(", "));

  const dagEdges = edges.reduce((total, list) => total + list.length, 0);
  const leaves = edges.filter((list) => list.length === 0).length;
  console.log("condensation: " + String(dagEdges) + " edges, " + String(leaves) + " leaf components");

  const height = new Array<number>(components.members.length).fill(0);
  for (let c = 0; c < edges.length; c++) {
    for (const callee of edges[c]) {
      height[c] = Math.max(height[c], height[callee] + 1);
    }
  }
  console.log("longest chain of components: " + String(Math.max(0, ...height) + (height.length > 0 ? 1 : 0)));

  const live = reachable(graph, roots);
  const dead: number[] = [];
  for (let node = 0; node < graph.size; node++) {
    if (!live.has(node)) {
      dead.push(node);
    }
  }
  console.log("unreachable from " + roots.join(", ") + ": " + (dead.length === 0 ? "(none)" : label(graph, dead)));

  // The reversed graph has the same components.
  const mirrored = tarjan(graph.reversed());
  const sizes = (c: Components): string =>
    c.members
      .map((m) => m.length)
      .sort((a, b) => b - a)
      .join(",");
  console.log("component sizes " + sizes(components) + "; reversed graph " + sizes(mirrored));
}

report(
  "parser",
  [
    ["main", "parseProgram"],
    ["parseProgram", "parseStatement"],
    ["parseStatement", "parseExpression"],
    ["parseStatement", "parseBlock"],
    ["parseBlock", "parseStatement"],
    ["parseExpression", "parseTerm"],
    ["parseTerm", "parseFactor"],
    ["parseFactor", "parseExpression"],
    ["parseFactor", "nextToken"],
    ["parseStatement", "expect"],
    ["expect", "nextToken"],
    ["expect", "fail"],
    ["nextToken", "skipSpace"],
    ["skipSpace", "skipSpace"],
    ["dumpTokens", "nextToken"],
    ["dumpTokens", "print"],
    ["main", "print"],
  ],
  ["main"],
);

report(
  "event loop",
  [
    ["start", "tick"],
    ["tick", "dispatch"],
    ["dispatch", "onTimer"],
    ["dispatch", "onInput"],
    ["onTimer", "schedule"],
    ["schedule", "tick"],
    ["onInput", "render"],
    ["render", "layout"],
    ["layout", "measure"],
    ["measure", "layout"],
    ["render", "paint"],
    ["legacyRender", "paint"],
    ["legacyRender", "legacyLayout"],
    ["legacyLayout", "legacyRender"],
  ],
  ["start"],
);

report(
  "pipeline",
  [
    ["a", "b"],
    ["b", "c"],
    ["c", "d"],
    ["a", "d"],
  ],
  ["a"],
);

const ring: [string, string][] = [];
for (let i = 0; i < 2000; i++) {
  ring.push(["f" + String(i), "f" + String((i + 1) % 2000)]);
}
const big = new Digraph();
for (const [from, to] of ring) {
  big.edge(from, to);
}
const bigComponents = tarjan(big);
console.log("== ring of 2000: " + String(bigComponents.members.length) + " component of " + String(bigComponents.members[0].length));
big.edge("f1999", "tail");
console.log("with a tail: " + String(tarjan(big).members.length) + " components");
