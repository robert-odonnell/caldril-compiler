import { Block, Func, IrError, isTerminator } from "./ir.ts";
import type { BinaryOp, Operand } from "./ir.ts";

interface Token {
  readonly text: string;
  readonly column: number;
}

const OPERATORS: readonly BinaryOp[] = ["+", "-", "*", "/", "%", "<", "=="];

const isDigit = (ch: string): boolean => ch >= "0" && ch <= "9";

function isNumber(text: string): boolean {
  const digits = text.startsWith("-") ? text.slice(1) : text;
  return digits !== "" && Array.from(digits).every(isDigit);
}

function isName(text: string): boolean {
  const ok = (ch: string): boolean => (ch >= "a" && ch <= "z") || (ch >= "A" && ch <= "Z") || ch === "_" || isDigit(ch);
  return text !== "" && !isDigit(text[0]) && Array.from(text).every(ok);
}

/** One line as tokens. Blanks, commas and parentheses only separate; `;` ends a statement; `#` a line. */
class Line {
  readonly number: number;
  private readonly tokens: Token[] = [];
  private readonly width: number;
  private index = 0;

  constructor(text: string, number: number) {
    this.number = number;
    let at = 0;
    while (at < text.length && text[at] !== "#") {
      const start = at;
      at++;
      if (" ,()".includes(text[start])) {
        continue;
      }
      while (text[start] !== ";" && at < text.length && !" ,();#".includes(text[at])) {
        at++;
      }
      this.tokens.push({ text: text.slice(start, at), column: start + 1 });
    }
    this.width = at;
  }

  get peek(): string {
    return this.index < this.tokens.length ? this.tokens[this.index].text : "";
  }

  /** Consumes the next token, which must pass the test, or fails saying what was expected there. */
  take(what: string, test: (text: string) => boolean): Token {
    const token = this.tokens.at(this.index);
    if (token === undefined || !test(token.text)) {
      const found = token === undefined ? "the end of the line" : `'${token.text}'`;
      throw new IrError(`expected ${what} but found ${found}`, this.number, token?.column ?? this.width + 1);
    }
    this.index++;
    return token;
  }
}

function operand(line: Line): Operand {
  const text = line.take("an operand", (word) => isName(word) || isNumber(word)).text;
  const value = parseInt(text, 10);
  return isNumber(text) ? { kind: "const", value: value === 0 ? 0 : value } : { kind: "var", name: text };
}

function statement(line: Line, first: string, block: Block, targets: [Token, number][]): void {
  const label = (): string => {
    const token = line.take("a label", isName);
    targets.push([token, line.number]);
    return token.text;
  };
  if (first === "goto") {
    block.instrs.push({ kind: "jump", target: label() });
  } else if (first === "br") {
    block.instrs.push({ kind: "branch", cond: operand(line), ifTrue: label(), ifFalse: label() });
  } else if (first === "ret") {
    block.instrs.push({ kind: "return", value: operand(line) });
  } else {
    line.take("'='", (text) => text === "=");
    const left = operand(line);
    if (line.peek === "" || line.peek === ";") {
      block.instrs.push({ kind: "move", dest: first, src: left });
      return;
    }
    const symbol = line.peek;
    const op = OPERATORS.find((candidate) => candidate === symbol);
    line.take("an operator", () => op !== undefined);
    if (op !== undefined) {
      block.instrs.push({ kind: "binary", dest: first, op, left, right: operand(line) });
    }
  }
}

export function parseFunc(source: string): Func {
  const blocks: Block[] = [];
  const starts = new Map<string, number>();
  const targets: [Token, number][] = [];
  const params: string[] = [];
  let name = "";
  const lines = source.split("\n");
  for (let i = 0; i < lines.length; i++) {
    const line = new Line(lines[i], i + 1);
    while (line.peek !== "") {
      const open = blocks.at(-1);
      if (name === "") {
        line.take("'func'", (text) => text === "func");
        name = line.take("a function name", isName).text;
        while (line.peek !== "" && line.peek !== ";") {
          params.push(line.take("a parameter", isName).text);
        }
      } else if (line.peek.endsWith(":")) {
        const label = line.peek.slice(0, line.peek.length - 1);
        line.take(starts.has(label) ? "a label not used before" : "a label", () => isName(label) && !starts.has(label));
        starts.set(label, i + 1);
        blocks.push(new Block(label, []));
        continue;
      } else if (open === undefined || open.instrs.some(isTerminator)) {
        line.take("a block label", () => false);
      } else {
        const first = line.take("an instruction", isName).text;
        statement(line, first, open, targets);
      }
      if (line.peek !== "") {
        line.take("';'", (text) => text === ";");
      }
    }
  }
  for (const block of blocks) {
    if (!block.instrs.some(isTerminator)) {
      throw new IrError(`block '${block.label}' does not end in goto, br or ret`, starts.get(block.label) ?? 0, 1);
    }
  }
  for (const [token, line] of targets) {
    if (!starts.has(token.text)) {
      throw new IrError(`unknown label '${token.text}'`, line, token.column);
    }
  }
  if (blocks.length === 0) {
    throw new IrError("a function needs at least one block", lines.length, 1);
  }
  return new Func(name, params, blocks);
}
