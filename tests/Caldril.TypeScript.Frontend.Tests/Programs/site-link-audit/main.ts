import { resolve, display, relative } from "./paths.ts";
import { Graph } from "./graph.ts";
import { breadthFirst, depthFirst } from "./search.ts";

interface Page {
  path: string;
  anchors: string[];
  links: string[];
}

const pages: Page[] = [
  {
    path: "/index",
    anchors: ["top"],
    links: ["guide/start", "reference/index", "/guide/start#intro"],
  },
  {
    path: "/guide/start",
    anchors: ["intro"],
    links: ["../reference/api#read", "./tips", "#intro", "../../outside"],
  },
  {
    path: "/guide/tips",
    anchors: ["fast"],
    links: ["../index", "../reference/api#old"],
  },
  {
    path: "/reference/index",
    anchors: [],
    links: ["api", "../guide/tips#fast", "history"],
  },
  {
    path: "/reference/api",
    anchors: ["read", "write"],
    links: ["../index#top"],
  },
  { path: "/draft/migration", anchors: ["new"], links: ["../reference/index"] },
];

interface Destination {
  path: string;
  fragment: string;
  relativePath: string;
}

function destination(page: string, link: string): Destination {
  const hash = link.indexOf("#");
  const path = hash < 0 ? link : link.slice(0, hash);
  const fragment = hash < 0 ? "" : link.slice(hash + 1);
  const base = page
    .split("/")
    .filter((p) => p.length > 0)
    .slice(0, -1);
  const resolved = resolve(base, path === "" ? page : path);
  return {
    path: display(resolved),
    fragment,
    relativePath: relative(base, resolved),
  };
}

function audit(entries: Page[], home: string): void {
  const index = new Map(entries.map((p) => [p.path, p] as const));
  const graph = new Graph(true);
  let broken = 0;
  for (const page of entries) {
    graph.addNode(page.path);
    const outgoing = new Set<string>();
    for (const link of page.links) {
      try {
        const dest = destination(page.path, link);
        const target = index.get(dest.path);
        if (target === undefined) throw new Error("missing page " + dest.path);
        if (dest.fragment !== "" && !target.anchors.includes(dest.fragment))
          throw new Error("missing anchor " + dest.fragment);
        if (!outgoing.has(dest.path)) {
          graph.addEdge(page.path, dest.path);
          outgoing.add(dest.path);
        }
        console.log(`${page.path} -> ${dest.relativePath} [${dest.fragment}]`);
      } catch (error) {
        if (!(error instanceof Error)) throw error;
        broken++;
        console.log(`${page.path} [${link}]: ${error.message}`);
      }
    }
  }
  const incoming = new Map<string, string[]>();
  for (const source of graph.nodes()) {
    for (const edge of graph.neighbours(source)) {
      const referring = incoming.get(edge.to) ?? [];
      referring.push(source);
      incoming.set(edge.to, referring);
    }
  }
  const popular = [...incoming].sort(([, a], [, b]) => b.length - a.length);
  for (const [path, referrers] of popular) {
    console.log(
      `${path} cited from ${referrers.length}: ${referrers.join(", ")}`,
    );
  }
  const seen = breadthFirst(graph, home);
  console.log("by distance: " + seen.join(" "));
  console.log("depth first: " + depthFirst(graph, home).join(" "));
  console.log(
    "orphan pages: [" +
      entries
        .filter((p) => !seen.includes(p.path))
        .map((p) => p.path)
        .join(", ") +
      "]",
  );
  console.log(`${graph.edgeCount()} edges, ${broken} broken links`);
}

audit(pages, "/index");

const revised = pages.map((p) =>
  p.path === "/index"
    ? { ...p, links: [...p.links, "draft/migration#new"] }
    : p,
);

console.log("after linking the migration guide");
audit(revised, "/index");
