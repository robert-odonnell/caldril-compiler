export class DisjointSets {
  private parent: number[] = [];
  private weight: number[] = [];

  constructor(count: number) {
    for (let node = 0; node < count; node++) {
      this.parent.push(node);
      this.weight.push(1);
    }
  }

  root(node: number): number {
    if (!Number.isInteger(node) || node < 0 || node >= this.parent.length) {
      throw new Error(`unknown cell ${node}`);
    }
    while (this.parent[node] !== node) {
      const grandparent = this.parent[this.parent[node]];
      this.parent[node] = grandparent;
      node = grandparent;
    }
    return node;
  }

  connect(left: number, right: number): boolean {
    let a = this.root(left);
    let b = this.root(right);
    if (a === b) return false;
    if (this.weight[a] < this.weight[b]) {
      [a, b] = [b, a];
    }
    this.parent[b] = a;
    this.weight[a] += this.weight[b];
    return true;
  }

  sizeOf(node: number): number {
    return this.weight[this.root(node)];
  }

  components(): number[][] {
    const members = new Map<number, number[]>();
    for (let i = 0; i < this.parent.length; i++) {
      const root = this.root(i);
      const group = members.get(root) ?? [];
      group.push(i);
      members.set(root, group);
    }
    return [...members.values()];
  }
}
