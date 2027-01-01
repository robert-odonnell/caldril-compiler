class Segment {
  children = new Map<string, Segment>();
  handler: string | undefined;
}

class Routes {
  private base = new Segment();

  register(path: string[], handler: string): void {
    let node = this.base;
    for (const part of path) {
      let child = node.children.get(part);
      if (child === undefined) {
        child = new Segment();
        node.children.set(part, child);
      }
      node = child;
    }
    node.handler = handler;
  }

  match(path: string[]): string | undefined {
    let node = this.base;
    let best = node.handler;
    for (const part of path) {
      const child = node.children.get(part);
      if (child === undefined) break;
      node = child;
      best = node.handler ?? best;
    }
    return best;
  }

  remove(path: string[]): boolean {
    const parents: Segment[] = [];
    let node = this.base;
    for (const part of path) {
      const child = node.children.get(part);
      if (child === undefined) return false;
      parents.push(node);
      node = child;
    }
    if (node.handler === undefined) return false;
    node.handler = undefined;
    for (let i = path.length - 1; i >= 0; i--) {
      if (node.children.size > 0 || node.handler !== undefined) break;
      const parent = parents.at(i);
      if (parent === undefined) throw new Error("Missing parent");
      parent.children.delete(path[i]);
      node = parent;
    }
    return true;
  }
}

function segments(path: string): string[] {
  return path.split("/").filter(part => part.length > 0);
}

const routes = new Routes();
routes.register([], "home");
routes.register(["api"], "index");
routes.register(["api", "v1"], "legacy");
routes.register(["api", "v2"], "current");
routes.register(["api", "v2", "media"], "media");

function probe(): void {
  const paths = [
    "/", "/api/v1/users", "/api/v2/media/a",
    "/api/v2", "/api/v2/items", "/apix",
  ];
  for (const path of paths) {
    console.log(`${path} -> ${routes.match(segments(path)) ?? "unmatched"}`);
  }
}

probe();
for (const obsolete of ["/api/v2", "/api/v2/media", "/api/v2", "/"]) {
  const removed = routes.remove(segments(obsolete));
  console.log(`remove ${obsolete}: ${removed}`);
  probe();
}
