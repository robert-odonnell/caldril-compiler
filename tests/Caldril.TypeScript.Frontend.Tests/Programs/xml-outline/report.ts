import { childElements, textContent } from "./nodes.ts";
import type { ElementNode, XmlNode } from "./nodes.ts";

export interface Outline {
  /** Levels of nesting: 1 for a root without child elements. */
  readonly depth: number;
  readonly elements: number;
  readonly attributes: number;
  readonly comments: number;
  /** Characters of text in the whole document. */
  readonly textLength: number;
  /** How many elements bear each name, in order of first appearance. */
  readonly counts: ReadonlyMap<string, number>;
}

export function outline(root: ElementNode): Outline {
  const counts = new Map<string, number>();
  let attributes = 0;
  let comments = 0;
  const visit = (element: ElementNode): number => {
    counts.set(element.name, (counts.get(element.name) ?? 0) + 1);
    attributes += element.attributes.size;
    comments += element.children.filter((child) => child.kind === "comment").length;
    return 1 + childElements(element).reduce((deepest, child) => Math.max(deepest, visit(child)), 0);
  };
  const depth = visit(root);
  let elements = 0;
  for (const count of counts.values()) elements += count;
  return { depth, elements, attributes, comments, textLength: textContent(root).length, counts };
}

function escapeMarkup(text: string, inAttribute: boolean): string {
  const escaped = text.replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;");
  return inAttribute ? escaped.replaceAll("\"", "&quot;") : escaped;
}

/** The start tag with its attributes in alphabetical order, so equal elements print alike. */
export function openingTag(element: ElementNode, selfClosing: boolean): string {
  const names = Array.from(element.attributes.keys()).sort();
  const attributes = names.map((name) => ` ${name}="${escapeMarkup(element.attributes.get(name) ?? "", true)}"`);
  return `<${element.name}${attributes.join("")}${selfClosing ? "/>" : ">"}`;
}

function printNode(node: XmlNode, indent: string, lines: string[]): void {
  switch (node.kind) {
    case "text":
      lines.push(`${indent}${escapeMarkup(node.text, false)}`);
      break;
    case "comment":
      lines.push(`${indent}<!-- ${node.text} -->`);
      break;
    case "element": {
      const only = node.children.length === 1 ? node.children[0] : undefined;
      if (node.children.length === 0) {
        lines.push(`${indent}${openingTag(node, true)}`);
      } else if (only !== undefined && only.kind === "text") {
        lines.push(`${indent}${openingTag(node, false)}${escapeMarkup(only.text, false)}</${node.name}>`);
      } else {
        lines.push(`${indent}${openingTag(node, false)}`);
        for (const child of node.children) printNode(child, `${indent}  `, lines);
        lines.push(`${indent}</${node.name}>`);
      }
      break;
    }
    default: {
      const unreachable: never = node;
      return unreachable;
    }
  }
}

/** The canonical form: one node per line, two spaces per level, attributes sorted, text normalized. */
export function prettyPrint(root: ElementNode): string[] {
  const lines: string[] = [];
  printNode(root, "", lines);
  return lines;
}
