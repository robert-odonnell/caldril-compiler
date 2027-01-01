// URLs of the simulated web (http only), links in page bodies, and robots rules.

export interface Url {
  readonly host: string;
  readonly path: string;
}

const SCHEME = "http://";

// Drops "." segments and doubled slashes and applies ".."; a trailing slash is kept.
export function normalizePath(path: string): string {
  const kept: string[] = [];
  for (const segment of path.split("/")) {
    if (segment === "..") {
      if (kept.length > 0) kept.pop();
    } else if (segment !== "" && segment !== ".") {
      kept.push(segment);
    }
  }
  if (kept.length === 0) return "/";
  const directory = path.endsWith("/") || path.endsWith("/.") || path.endsWith("/..");
  return `/${kept.join("/")}${directory ? "/" : ""}`;
}

export function parseUrl(text: string): Url | undefined {
  if (!text.startsWith(SCHEME)) return undefined;
  const rest = text.slice(SCHEME.length);
  const slash = rest.indexOf("/");
  const host = slash < 0 ? rest : rest.slice(0, slash);
  if (host === "") return undefined;
  return { host, path: slash < 0 ? "/" : normalizePath(rest.slice(slash)) };
}

export function formatUrl(url: Url): string {
  return `${SCHEME}${url.host}${url.path}`;
}

// The page a link on `base` leads to, without its query and fragment. Nothing for a link that
// leads to no page of this web: another scheme, or a fragment alone.
export function resolveLink(base: Url, href: string): Url | undefined {
  let target = href.trim();
  for (const mark of ["#", "?"]) {
    const at = target.indexOf(mark);
    if (at >= 0) target = target.slice(0, at);
  }
  if (target === "") return undefined;
  if (target.startsWith(SCHEME)) return parseUrl(target);
  if (target.includes(":")) return undefined;
  if (target.startsWith("/")) return { host: base.host, path: normalizePath(target) };
  const directory = base.path.slice(0, base.path.lastIndexOf("/") + 1);
  return { host: base.host, path: normalizePath(directory + target) };
}

// The values of the href attributes in a page body, in order.
export function extractLinks(body: string): string[] {
  const marker = 'href="';
  const links: string[] = [];
  let at = body.indexOf(marker);
  while (at >= 0) {
    const start = at + marker.length;
    const end = body.indexOf('"', start);
    if (end < 0) break;
    links.push(body.slice(start, end));
    at = body.indexOf(marker, end + 1);
  }
  return links;
}

// The path prefixes a robots file disallows for every agent ("User-agent: *").
export function parseRobots(text: string): string[] {
  const prefixes: string[] = [];
  let applies = false;
  for (const raw of text.split("\n")) {
    const line = raw.trim();
    const colon = line.indexOf(":");
    if (line.startsWith("#") || colon < 0) continue;
    const field = line.slice(0, colon).trim().toLowerCase();
    const value = line.slice(colon + 1).trim();
    if (field === "user-agent") {
      applies = value === "*";
    } else if (field === "disallow" && applies && value !== "") {
      prefixes.push(value);
    }
  }
  return prefixes;
}
