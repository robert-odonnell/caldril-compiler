export type GraphEvent<Id> =
  | { readonly type: "added"; readonly node: Id }
  | { readonly type: "removed"; readonly node: Id }
  | { readonly type: "linked" | "unlinked"; readonly from: Id; readonly to: Id };

export type GraphListener<Id> = (event: GraphEvent<Id>) => void;

export class CycleError extends Error {
  override name = "CycleError";

  constructor(public readonly path: readonly string[]) {
    super(`Circular dependency: ${path.join(" -> ")}`);
  }
}

export class MissingNodeError extends Error {
  constructor(id: string | number) {
    super(`No node ${String(id)}`);
    this.name = "MissingNodeError";
  }
}

export interface Visitor<Id, Data, R> {
  (id: Id, data: Data, dependencies: ReadonlyMap<Id, R>): R;
}

/** What depends on what. A node's data can be anything. */
export class DependencyGraph<Data = undefined, Id extends string | number = string> {
  private readonly nodes: Map<Id, { data: Data; readonly needs: Set<Id>; readonly neededBy: Set<Id> }> = new Map<Id, { data: Data; readonly needs: Set<Id>; readonly neededBy: Set<Id> }>();
  private readonly listeners: Set<GraphListener<Id>> = new Set();
  private order: readonly Id[] | undefined;

  static of(table: Readonly<Record<string, readonly string[]>>): DependencyGraph<undefined, string> {
    const graph = new DependencyGraph<undefined, string>();
    for (const id of Object.keys(table)) graph.add(id, undefined);
    for (const [id, needs] of Object.entries(table)) {
      for (const need of needs) graph.add(need, undefined).link(id, need);
    }
    return graph;
  }

  get size(): number {
    return this.nodes.size;
  }

  add(id: Id, data: Data): this {
    const known = this.nodes.get(id);
    if (known) known.data = data;
    else {
      this.nodes.set(id, { data, needs: new Set(), neededBy: new Set() });
      this.changed({ type: "added", node: id });
    }
    return this;
  }

  has = (id: Id): boolean => this.nodes.has(id);

  data(id: Id): Data {
    return this.node(id).data;
  }

  remove(id: Id): boolean {
    const node = this.nodes.get(id);
    if (!node) return false;
    for (const need of node.needs) this.unlink(id, need);
    for (const user of node.neededBy) this.unlink(user, id);
    this.nodes.delete(id);
    this.changed({ type: "removed", node: id });
    return true;
  }

  link(from: Id, ...needs: Id[]): this {
    const node = this.node(from);
    for (const to of needs) {
      const target = this.node(to);
      if (node.needs.has(to)) continue;
      node.needs.add(to);
      target.neededBy.add(from);
      this.changed({ type: "linked", from, to });
    }
    return this;
  }

  unlink(from: Id, to: Id): boolean {
    if (this.nodes.get(from)?.needs.delete(to) !== true) return false;
    this.nodes.get(to)!.neededBy.delete(from);
    this.changed({ type: "unlinked", from, to });
    return true;
  }

  /** Every node after all it needs. Throws a CycleError where there is no such order. */
  sorted(): readonly Id[] {
    if (this.order) return this.order;
    const done = new Set<Id>();
    const path: Id[] = [];
    const visit = (id: Id): void => {
      if (done.has(id)) return;
      const start = path.indexOf(id);
      if (start !== -1) throw new CycleError([...path.slice(start), id].map((step) => String(step)));
      path.push(id);
      for (const need of this.nodes.get(id)!.needs) visit(need);
      path.pop();
      done.add(id);
    };
    for (const id of this.nodes.keys()) visit(id);
    return (this.order = [...done]);
  }

  /** The nodes in groups; those of one group need only what is in earlier ones. */
  layers(): Id[][] {
    const depth = new Map<Id, number>();
    for (const id of this.sorted()) {
      depth.set(id, Math.max(-1, ...Array.from(this.node(id).needs, (need) => depth.get(need)!)) + 1);
    }
    const groups: Id[][] = [];
    for (const [id, level] of depth) {
      const group = groups.at(level);
      if (group) group.push(id);
      else groups.push([id]);
    }
    return groups;
  }

  *dependents(id: Id, seen: Set<Id> = new Set([id])): Generator<Id, void, undefined> {
    for (const user of [...this.node(id).neededBy]) {
      if (seen.has(user)) continue;
      seen.add(user);
      yield user;
      yield* this.dependents(user, seen);
    }
  }

  evaluate<R>(visitor: Visitor<Id, Data, R>): Map<Id, R> {
    const results = new Map<Id, R>();
    for (const id of this.sorted()) {
      const { data, needs } = this.node(id);
      results.set(id, visitor(id, data, new Map<Id, R>([...needs].map((need) => [need, results.get(need)!]))));
    }
    return results;
  }

  onChange(listener: GraphListener<Id>): Disposable {
    this.listeners.add(listener);
    return { [Symbol.dispose]: () => { this.listeners.delete(listener); } };
  }

  private node(id: Id) {
    const node = this.nodes.get(id);
    if (!node) throw new MissingNodeError(id);
    return node;
  }

  private changed(event: GraphEvent<Id>): void {
    this.order = undefined;
    this.listeners.forEach((listener) => listener(event));
  }
}
