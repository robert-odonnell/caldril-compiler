import { XmlError, sameTree } from "./nodes.ts";
import type { ElementNode } from "./nodes.ts";
import { parseXml } from "./parser.ts";
import { QueryError, evaluate } from "./query.ts";
import { outline, prettyPrint } from "./report.ts";

const LIBRARY = `<!-- a small catalogue -->
<library name="Riverside &amp; Co" city="Delft">
  <book id="b1" lang="en">
    <title>Dune</title>
    <author>Frank Herbert</author>
    <year>1965</year>
    <tag>sf</tag><tag>desert</tag>
  </book>
  <book lang="fr" id="b2">
    <title>Le Petit Prince</title>
    <author>A. de Saint-Exupery</author>
    <year>1943</year>
    <tag>fable</tag>
  </book>
  <book id="b3">
    <title>Good   Omens</title>
    <author>Terry Pratchett</author>
    <author>Neil Gaiman</author>
    <year>1990</year>
    <tag>comedy</tag><tag>sf</tag>
  </book>
  <magazine id="m1" lang="en" issue="42"/>
</library>`;

const PAGE = `<html>
  <head><title>Tea &amp; Biscuits</title></head>
  <body class='plain' id="top">
    <!-- navigation comes later -->
    <h1>Tea</h1>
    <p>Steep for <b>3</b> minutes at 95 &lt; 100
       degrees.</p>
    <p>Say &quot;when&quot;.<br/>Then pour.</p>
    <img src="pot.png" alt='a "brown" teapot'/>
  </body>
</html>`;

const NESTED = `<doc>
  <section id="s1">
    <para>one</para>
    <section id="s1.1">
      <para>two</para>
      <section id="s1.1.1"><para>three</para></section>
    </section>
  </section>
  <section id="s2"><para>four</para><note/></section>
</doc>`;

const sources: readonly (readonly [string, string])[] = [["library", LIBRARY], ["page", PAGE], ["nested", NESTED]];
const documents = new Map<string, ElementNode>();

console.log("-- documents");
for (const [name, source] of sources) {
  const root = parseXml(source);
  documents.set(name, root);
  const stats = outline(root);
  const canonical = prettyPrint(root);
  const reparsed = parseXml(canonical.join("\n"));
  const stable = prettyPrint(reparsed).join("\n") === canonical.join("\n");
  const sizes = `elements ${stats.elements}, attributes ${stats.attributes}, comments ${stats.comments}, characters of text ${stats.textLength}`;
  console.log(`${name}: depth ${stats.depth}, ${sizes}`);
  console.log(`  ${Array.from(stats.counts, ([element, count]) => `${element} ${count}`).join(", ")}`);
  console.log(`  canonical form: ${canonical.length} lines; re-parses to an equal tree: ${sameTree(root, reparsed)}; prints the same again: ${stable}`);
  if (name === "page") {
    for (const line of canonical) console.log(`  | ${line}`);
  }
}

function run(name: string, path: string): string {
  const root = documents.get(name);
  if (root === undefined) throw new Error(`there is no document '${name}'`);
  try {
    const results = evaluate(path, root);
    return results.length === 0 ? "nothing" : `${results.length}: ${results.join(" | ")}`;
  } catch (error) {
    if (!(error instanceof QueryError)) throw error;
    return `QueryError at column ${error.column}: ${error.message}`;
  }
}

const queries: readonly (readonly [string, string])[] = [
  ["library", "/library/book/title/text()"],
  ["library", "//author/text()"],
  ["library", "//book[@lang=\"fr\"]/title/text()"],
  ["library", "//book[@lang]/@id"],
  ["library", "/library/*[@id][@lang=\"en\"]"],
  ["library", "/library/book/tag[1]/text()"],
  ["library", "//book[3]/author[2]/text()"],
  ["library", "/library/@name"],
  ["library", "/library/pamphlet"],
  ["nested", "//section//para/text()"],
  ["nested", "//*[@id=\"s1.1\"]//section/@id"],
  ["nested", "/doc/*/*"],
  ["page", "//p[1]/text()"],
  ["page", "//img/@alt"],
  ["page", "html/body"],
  ["page", "//p[0]"],
  ["page", "/html/@id/body"],
];
console.log("-- queries");
for (const [name, path] of queries) {
  console.log(`${name.padEnd(8)}${path.padEnd(31)} ${run(name, path)}`);
}

const malformed: readonly (readonly [string, string])[] = [
  ["mismatched tag", "<list>\n  <item>one</item>\n  <item>two</itm>\n</list>"],
  ["unclosed element", "<list>\n  <item>one</item>\n  <group>\n    <item>two</item>\n"],
  ["duplicate attribute", "<list>\n  <item id=\"a\" kind=\"x\" id=\"b\"/>\n</list>"],
  ["unknown entity", "<p>fish &amp; chips&nbsp;twice</p>"],
  ["bare ampersand", "<p>research & development</p>"],
  ["unquoted value", "<a href=index.html>home</a>"],
  ["unclosed comment", "<a>\n  <!-- to do\n</a>"],
  ["second root", "<a/>\n<b/>"],
  ["text outside root", "<a/>\ntrailing words"],
];
console.log("-- malformed documents");
for (const [label, source] of malformed) {
  try {
    const root = parseXml(source);
    console.log(`${label}: accepted as <${root.name}>, which is wrong`);
  } catch (error) {
    if (!(error instanceof XmlError)) throw error;
    console.log(`${label.padEnd(20)}line ${error.line}, column ${String(error.column).padStart(2)}: ${error.message}`);
  }
}
