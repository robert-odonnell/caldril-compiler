class TrieNode {
  readonly children = new Map<string, TrieNode>();
  isWord = false;
  passCount = 0;
}

export class Trie {
  private readonly root = new TrieNode();
  private words = 0;

  get size(): number {
    return this.words;
  }

  insert(word: string): boolean {
    if (this.has(word)) {
      return false;
    }
    let node = this.root;
    for (const ch of word) {
      let child = node.children.get(ch);
      if (child === undefined) {
        child = new TrieNode();
        node.children.set(ch, child);
      }
      child.passCount++;
      node = child;
    }
    node.isWord = true;
    this.words++;
    return true;
  }

  private findNode(prefix: string): TrieNode | null {
    let node = this.root;
    for (const ch of prefix) {
      const child = node.children.get(ch);
      if (child === undefined) {
        return null;
      }
      node = child;
    }
    return node;
  }

  has(word: string): boolean {
    const node = this.findNode(word);
    return node !== null && node.isWord;
  }

  countWithPrefix(prefix: string): number {
    if (prefix === "") {
      return this.words;
    }
    const node = this.findNode(prefix);
    return node === null ? 0 : node.passCount;
  }

  complete(prefix: string, limit = 10): string[] {
    const start = this.findNode(prefix);
    const results: string[] = [];
    if (start === null) {
      return results;
    }
    const visit = (node: TrieNode, path: string): void => {
      if (results.length >= limit) {
        return;
      }
      if (node.isWord) {
        results.push(path);
      }
      const keys = [...node.children.keys()].sort();
      for (const key of keys) {
        visit(node.children.get(key)!, path + key);
      }
    };
    visit(start, prefix);
    return results;
  }

  remove(word: string): boolean {
    if (!this.has(word)) {
      return false;
    }
    let node = this.root;
    for (const ch of word) {
      const child = node.children.get(ch)!;
      child.passCount--;
      if (child.passCount === 0) {
        node.children.delete(ch);
        this.words--;
        return true;
      }
      node = child;
    }
    node.isWord = false;
    this.words--;
    return true;
  }

  longestCommonPrefix(): string {
    let prefix = "";
    let node = this.root;
    while (node.children.size === 1 && !node.isWord) {
      const [key, child] = [...node.children.entries()][0];
      prefix += key;
      node = child;
    }
    return prefix;
  }
}
