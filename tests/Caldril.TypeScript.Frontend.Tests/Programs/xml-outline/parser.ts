import { ENTITIES, XmlError, locate } from "./nodes.ts";
import type { ElementNode, XmlNode } from "./nodes.ts";

interface OpenTag {
  readonly kind: "open";
  readonly offset: number;
  readonly name: string;
  readonly attributes: ReadonlyMap<string, string>;
  readonly selfClosing: boolean;
}

type Token =
  | OpenTag
  | { readonly kind: "close"; readonly offset: number; readonly name: string }
  | { readonly kind: "text"; readonly offset: number; readonly text: string }
  | { readonly kind: "comment"; readonly offset: number; readonly text: string };

function isNameChar(ch: string): boolean {
  const letter = (ch >= "a" && ch <= "z") || (ch >= "A" && ch <= "Z") || ch === "_";
  return letter || (ch >= "0" && ch <= "9") || ch === "-" || ch === "." || ch === ":";
}

function isSpace(ch: string): boolean {
  return ch === " " || ch === "\t" || ch === "\n" || ch === "\r";
}

/** Cuts the text into tags, comments and text, one token per call. */
class Tokenizer {
  private readonly source: string;
  private pos = 0;

  constructor(source: string) {
    this.source = source;
  }

  error(message: string, offset: number): XmlError {
    const [line, column] = locate(this.source, offset);
    return new XmlError(message, line, column);
  }

  /** The next token, or undefined at the end. Text that is only white space gives no token. */
  next(): Token | undefined {
    while (this.pos < this.source.length) {
      const offset = this.pos;
      if (this.source.startsWith("<!--", offset)) {
        const end = this.source.indexOf("-->", offset + 4);
        if (end < 0) throw this.error("comment is never closed", offset);
        this.pos = end + 3;
        return { kind: "comment", offset, text: this.source.slice(offset + 4, end).trim() };
      }
      if (this.source.startsWith("</", offset)) {
        this.pos += 2;
        const name = this.name("an element name after '</'");
        this.skipSpaces();
        if (!this.accept(">")) throw this.error(`expected '>' to end </${name}`, this.pos);
        return { kind: "close", offset, name };
      }
      if (this.source[offset] === "<") return this.openTag();
      const end = this.source.indexOf("<", offset);
      this.pos = end < 0 ? this.source.length : end;
      const raw = this.source.slice(offset, this.pos);
      const words = this.decode(raw, offset).split(" ").filter((word) => word !== "");
      // The token is placed at its first character that is not white space.
      if (words.length > 0) return { kind: "text", offset: offset + raw.length - raw.trimStart().length, text: words.join(" ") };
    }
    return undefined;
  }

  private accept(text: string): boolean {
    const found = this.source.startsWith(text, this.pos);
    if (found) this.pos += text.length;
    return found;
  }

  private skipSpaces(): void {
    while (this.pos < this.source.length && isSpace(this.source[this.pos])) this.pos += 1;
  }

  private name(wanted: string): string {
    const start = this.pos;
    while (this.pos < this.source.length && isNameChar(this.source[this.pos])) this.pos += 1;
    if (this.pos === start) throw this.error(`expected ${wanted}`, start);
    return this.source.slice(start, this.pos);
  }

  private openTag(): OpenTag {
    const offset = this.pos;
    this.pos += 1;
    const name = this.name("an element name after '<'");
    const attributes = new Map<string, string>();
    for (;;) {
      this.skipSpaces();
      if (this.accept("/>")) return { kind: "open", offset, name, attributes, selfClosing: true };
      if (this.accept(">")) return { kind: "open", offset, name, attributes, selfClosing: false };
      if (this.pos >= this.source.length) throw this.error(`tag <${name} is never closed`, offset);
      const start = this.pos;
      const attribute = this.name("an attribute name, '>' or '/>'");
      if (attributes.has(attribute)) throw this.error(`duplicate attribute '${attribute}' in <${name}>`, start);
      this.skipSpaces();
      if (!this.accept("=")) throw this.error(`attribute '${attribute}' has no value`, this.pos);
      this.skipSpaces();
      const quote = this.accept("\"") ? "\"" : this.accept("'") ? "'" : undefined;
      if (quote === undefined) throw this.error(`the value of '${attribute}' must be quoted`, this.pos);
      const end = this.source.indexOf(quote, this.pos);
      if (end < 0) throw this.error(`the value of '${attribute}' is never closed`, this.pos - 1);
      attributes.set(attribute, this.decode(this.source.slice(this.pos, end), this.pos));
      this.pos = end + 1;
    }
  }

  /** Replaces entities by their characters and every white-space character by a space. */
  private decode(raw: string, offset: number): string {
    let decoded = "";
    let at = 0;
    for (let amp = raw.indexOf("&"); amp >= 0; amp = raw.indexOf("&", at)) {
      const semicolon = raw.indexOf(";", amp);
      if (semicolon < 0 || semicolon - amp > 6) throw this.error("'&' must be written as &amp;", offset + amp);
      const name = raw.slice(amp + 1, semicolon);
      const entity = ENTITIES.find(([known]) => known === name);
      if (entity === undefined) throw this.error(`unknown entity '&${name};'`, offset + amp);
      decoded += raw.slice(at, amp) + entity[1];
      at = semicolon + 1;
    }
    return Array.from(decoded + raw.slice(at), (ch) => (isSpace(ch) ? " " : ch)).join("");
  }
}

interface OpenElement {
  readonly offset: number;
  readonly name: string;
  readonly attributes: ReadonlyMap<string, string>;
  readonly children: XmlNode[];
}

/** Builds the tree from the token stream, keeping the open elements on a stack. */
class TreeBuilder {
  private readonly tokenizer: Tokenizer;
  private readonly source: string;
  private readonly open: OpenElement[] = [];
  private root: ElementNode | undefined;

  constructor(source: string) {
    this.source = source;
    this.tokenizer = new Tokenizer(source);
  }

  build(): ElementNode {
    for (let token = this.tokenizer.next(); token !== undefined; token = this.tokenizer.next()) {
      this.accept(token);
    }
    const unclosed = this.open.at(-1);
    if (unclosed !== undefined) throw this.tokenizer.error(`<${unclosed.name}> is never closed`, unclosed.offset);
    if (this.root === undefined) throw this.tokenizer.error("the document has no root element", this.source.length);
    return this.root;
  }

  private accept(token: Token): void {
    switch (token.kind) {
      case "text":
        this.place({ kind: "text", text: token.text }, token.offset);
        break;
      case "comment":
        this.place({ kind: "comment", text: token.text }, token.offset);
        break;
      case "open":
        if (token.selfClosing) {
          this.place({ kind: "element", name: token.name, attributes: token.attributes, children: [] }, token.offset);
        } else {
          this.open.push({ offset: token.offset, name: token.name, attributes: token.attributes, children: [] });
        }
        break;
      case "close": {
        const element = this.open.at(-1);
        if (element === undefined) throw this.tokenizer.error(`</${token.name}> closes nothing`, token.offset);
        if (element.name !== token.name) {
          const [line, column] = locate(this.source, element.offset);
          throw this.tokenizer.error(`</${token.name}> does not match <${element.name}> opened at ${line}:${column}`, token.offset);
        }
        this.open.pop();
        this.place({ kind: "element", name: element.name, attributes: element.attributes, children: element.children }, element.offset);
        break;
      }
      default: {
        const unreachable: never = token;
        return unreachable;
      }
    }
  }

  /** Adds a finished node to the innermost open element, or makes it the root. */
  private place(node: XmlNode, offset: number): void {
    const parent = this.open.at(-1);
    if (parent !== undefined) {
      parent.children.push(node);
    } else if (node.kind === "text") {
      throw this.tokenizer.error("text outside the root element", offset);
    } else if (node.kind === "element") {
      if (this.root !== undefined) throw this.tokenizer.error(`<${node.name}> is a second root element`, offset);
      this.root = node;
    }
  }
}

export function parseXml(source: string): ElementNode {
  return new TreeBuilder(source).build();
}
