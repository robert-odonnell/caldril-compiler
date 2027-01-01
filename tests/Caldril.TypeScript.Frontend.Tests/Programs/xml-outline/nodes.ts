export interface ElementNode {
  readonly kind: "element";
  readonly name: string;
  readonly attributes: ReadonlyMap<string, string>;
  readonly children: readonly XmlNode[];
}

export interface TextNode {
  readonly kind: "text";
  /** Entities decoded, runs of white space collapsed to one space, trimmed; never empty. */
  readonly text: string;
}

export interface CommentNode {
  readonly kind: "comment";
  readonly text: string;
}

export type XmlNode = ElementNode | TextNode | CommentNode;

/** The document is not well formed; the position is that of the offending construct. */
export class XmlError extends Error {
  readonly line: number;
  readonly column: number;

  constructor(message: string, line: number, column: number) {
    super(message);
    this.name = "XmlError";
    this.line = line;
    this.column = column;
  }
}

/** The five predefined entities: name and character. */
export const ENTITIES: readonly (readonly [string, string])[] = [
  ["amp", "&"], ["lt", "<"], ["gt", ">"], ["quot", "\""], ["apos", "'"],
];

/** Line and column, both from 1, of an offset into the text. */
export function locate(text: string, offset: number): [number, number] {
  const before = text.slice(0, offset).split("\n");
  return [before.length, before[before.length - 1].length + 1];
}

export function childElements(node: ElementNode): ElementNode[] {
  const elements: ElementNode[] = [];
  for (const child of node.children) {
    if (child.kind === "element") elements.push(child);
  }
  return elements;
}

/** All the text below a node, in document order, pieces joined by one space. */
export function textContent(node: XmlNode): string {
  if (node.kind === "text") return node.text;
  if (node.kind === "comment") return "";
  return node.children.map(textContent).filter((text) => text !== "").join(" ");
}

/** Structural equality. The order of attributes does not matter; the order of children does. */
export function sameTree(a: XmlNode, b: XmlNode): boolean {
  if (a.kind !== "element") return b.kind !== "element" && b.kind === a.kind && b.text === a.text;
  if (b.kind !== "element" || a.name !== b.name) return false;
  if (a.attributes.size !== b.attributes.size || a.children.length !== b.children.length) return false;
  for (const [name, value] of a.attributes) {
    if (b.attributes.get(name) !== value) return false;
  }
  return a.children.every((child, index) => sameTree(child, b.children[index]));
}
