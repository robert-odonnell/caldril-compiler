export type Comparator<T> = (a: T, b: T) => number;

interface TreeNode<T> {
  value: T;
  left: TreeNode<T> | null;
  right: TreeNode<T> | null;
}

export class BinarySearchTree<T> {
  private root: TreeNode<T> | null = null;
  private count = 0;

  private readonly compare: Comparator<T>;

  constructor(compare: Comparator<T>) {
    this.compare = compare;
  }

  get size(): number {
    return this.count;
  }

  insert(value: T): boolean {
    const node: TreeNode<T> = { value, left: null, right: null };
    if (this.root === null) {
      this.root = node;
      this.count++;
      return true;
    }
    let current = this.root;
    while (true) {
      const order = this.compare(value, current.value);
      if (order === 0) {
        return false;
      }
      if (order < 0) {
        if (current.left === null) {
          current.left = node;
          break;
        }
        current = current.left;
      } else {
        if (current.right === null) {
          current.right = node;
          break;
        }
        current = current.right;
      }
    }
    this.count++;
    return true;
  }

  has(value: T): boolean {
    let current = this.root;
    while (current !== null) {
      const order = this.compare(value, current.value);
      if (order === 0) {
        return true;
      }
      current = order < 0 ? current.left : current.right;
    }
    return false;
  }

  delete(value: T): boolean {
    const before = this.count;
    this.root = this.deleteFrom(this.root, value);
    return this.count < before;
  }

  private deleteFrom(node: TreeNode<T> | null, value: T): TreeNode<T> | null {
    if (node === null) {
      return null;
    }
    const order = this.compare(value, node.value);
    if (order < 0) {
      node.left = this.deleteFrom(node.left, value);
      return node;
    }
    if (order > 0) {
      node.right = this.deleteFrom(node.right, value);
      return node;
    }
    if (node.left === null) {
      this.count--;
      return node.right;
    }
    if (node.right === null) {
      this.count--;
      return node.left;
    }
    let successor = node.right;
    while (successor.left !== null) {
      successor = successor.left;
    }
    node.value = successor.value;
    node.right = this.deleteFrom(node.right, successor.value);
    return node;
  }

  min(): T | undefined {
    let current = this.root;
    if (current === null) {
      return undefined;
    }
    while (current.left !== null) {
      current = current.left;
    }
    return current.value;
  }

  max(): T | undefined {
    let current = this.root;
    if (current === null) {
      return undefined;
    }
    while (current.right !== null) {
      current = current.right;
    }
    return current.value;
  }

  height(): number {
    const measure = (node: TreeNode<T> | null): number =>
      node === null ? 0 : 1 + Math.max(measure(node.left), measure(node.right));
    return measure(this.root);
  }

  inOrder(visit: (value: T) => void): void {
    const walk = (node: TreeNode<T> | null): void => {
      if (node === null) {
        return;
      }
      walk(node.left);
      visit(node.value);
      walk(node.right);
    };
    walk(this.root);
  }

  toArray(): T[] {
    const out: T[] = [];
    this.inOrder((value) => out.push(value));
    return out;
  }

  range(low: T, high: T): T[] {
    const out: T[] = [];
    const walk = (node: TreeNode<T> | null): void => {
      if (node === null) {
        return;
      }
      const aboveLow = this.compare(node.value, low) >= 0;
      const belowHigh = this.compare(node.value, high) <= 0;
      if (aboveLow) {
        walk(node.left);
      }
      if (aboveLow && belowHigh) {
        out.push(node.value);
      }
      if (belowHigh) {
        walk(node.right);
      }
    };
    walk(this.root);
    return out;
  }

  levels(): T[][] {
    const result: T[][] = [];
    let level: TreeNode<T>[] = this.root === null ? [] : [this.root];
    while (level.length > 0) {
      result.push(level.map((node) => node.value));
      const next: TreeNode<T>[] = [];
      for (const node of level) {
        if (node.left !== null) {
          next.push(node.left);
        }
        if (node.right !== null) {
          next.push(node.right);
        }
      }
      level = next;
    }
    return result;
  }
}
