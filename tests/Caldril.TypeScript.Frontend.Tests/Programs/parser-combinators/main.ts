import { ConfigError, buildGrammar, loadConfig } from "./config.ts";
import type { Value } from "./config.ts";
import { ParseError, between, lazy, literal, span } from "./parser.ts";
import type { Parser } from "./parser.ts";
import { QueryError, buildPathParser, census, kindName, layout, lookup, render } from "./query.ts";

const grammar = buildGrammar();
const pathParser = buildPathParser();

const SAMPLE = [
  "# gateway deployment",
  'name = "edge-gateway"   # shown in the console',
  "version = 3",
  "debug = false",
  "ratio = -0.75",
  'tags = ["blue", "canary", "eu-west"]',
  'motd = "two\\nlines, \\"quoted\\", tab\\t\\u0041\\u0042"',
  "limits { burst = 250 rate = 12.5 windows = [1, 5, 15] }",
  "server {",
  '  host = "10.0.0.7"',
  "  ports = [80, 443, 8443]",
  "  tls {",
  "    enabled = true",
  '    cert = "/etc/ssl/gw.pem"',
  "    ciphers = []",
  "  }",
  "  routes = [",
  '    { path = "/api" weight = 3 },',
  '    { path = "/static" weight = 1 }',
  "  ]",
  "}",
  "",
].join("\n");

function describeError(error: unknown): string {
  if (error instanceof ParseError) {
    return `line ${error.line}, column ${error.column}: ${error.message}`;
  }
  if (error instanceof ConfigError) {
    return `line ${error.line}: ${error.message}`;
  }
  if (error instanceof QueryError) {
    return error.message;
  }
  throw error;
}

function query(root: Value, path: string): void {
  try {
    const found = lookup(root, pathParser.parse(path));
    console.log(`  ${path} -> ${kindName(found)} ${render(found)}`);
  } catch (error) {
    console.log(`  ${path} -> error: ${describeError(error)}`);
  }
}

function numbersAt(root: Value, path: string): number[] {
  const found = lookup(root, pathParser.parse(path));
  const items = found.kind === "list" ? found.items : [];
  return items.flatMap((item) => (item.kind === "number" ? [item.value] : []));
}

// The library on its own: three small grammars with different result types.
const integer = span("digit", 1, (ch) => ch >= "0" && ch <= "9").map((digits) => parseInt(digits, 10));
const comma = literal(",").skip(span("space", 0, (ch) => ch === " "));
const total = integer.sepBy(comma).map((values) => values.reduce((sum, value) => sum + value, 0));
console.log(`sum of "3, 14, 15, 92, 65": ${total.parse("3, 14, 15, 92, 65")}`);

const pair = span("name", 1, (ch) => ch >= "a" && ch <= "z").skip(literal(":")).andThen(integer);
const pairs = pair.sepBy(literal(";")).parse("ada:36;grace:85;alan:41");
const oldest = pairs.reduce((best, next) => (next[1] > best[1] ? next : best), ["nobody", 0]);
console.log(`pairs: ${pairs.length}, oldest ${oldest[0]} at ${oldest[1]}`);

const depth: Parser<number> = lazy(() =>
  between(literal("("), depth.many(), literal(")")).map((inner) => 1 + inner.reduce((a, b) => Math.max(a, b), 0)),
);
console.log(`nesting of "((()())(()))": ${depth.parse("((()())(()))")}, of "()": ${depth.parse("()")}`);

const root = loadConfig(grammar, SAMPLE);
const counts = new Map<string, number>();
census(root, counts);
const kinds = [...counts.keys()].sort();
console.log("values: " + kinds.map((kind) => `${counts.get(kind) ?? 0} ${kind}`).join(", "));

console.log("queries:");
for (const path of ["name", "version", "ratio", "tags[2]", "motd", "limits.windows", "server.tls.enabled",
  "server.tls.ciphers", "server.routes[1].path", "server.routes[0]", "limits"]) {
  query(root, path);
}
const ports = numbersAt(root, "server.ports");
const windows = numbersAt(root, "limits.windows");
console.log(`  ports: ${ports.length}, sum ${ports.reduce((a, b) => a + b, 0)}; windows sum ${windows.reduce((a, b) => a + b, 0)}`);
for (const path of ["server.tls.key", "colour", "server.ports[3]", "name.first", "version[0]", "tags.[0]", "server..host"]) {
  query(root, path);
}

console.log("canonical layout of server:");
const server = lookup(root, pathParser.parse("server"));
const serverLines = server.kind === "section" ? layout(server.entries, "  ") : [];
for (const line of serverLines) {
  console.log(line);
}
const printed = root.kind === "section" ? layout(root.entries, "").join("\n") : "";
const again = loadConfig(grammar, printed);
const reprinted = again.kind === "section" ? layout(again.entries, "").join("\n") : "";
console.log(`round trip: ${printed.split("\n").length} lines, ${printed.length} characters, stable ${printed === reprinted}`);

console.log("malformed files:");
const broken: readonly string[] = [
  "port = ",
  "tags = [1, 2,, 3]",
  "tags = [1, 2",
  'name = "unterminated',
  'path = "C:\\q"',
  'code = "\\u12G4"',
  "server { host = \"a\"\n  port = 80\n",
  "ratio = 12.\nnext = 1",
  "debug = truthy",
  "limit = 5 = 6",
  "a = 1\nb { c = 2\n  c = 3 }",
  "list = [{ x = 1 x = 2 }]\n",
];
for (const text of broken) {
  const shown = text.split("\n").join("\\n");
  try {
    const value = loadConfig(grammar, text);
    console.log(`  ${shown} -> ${render(value)}`);
  } catch (error) {
    console.log(`  ${shown} -> ${describeError(error)}`);
  }
}
