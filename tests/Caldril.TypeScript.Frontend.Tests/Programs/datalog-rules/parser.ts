import { ANONYMOUS, DatalogSyntaxError } from "./terms.ts";
import type { Atom, Literal, Program, Rule, Term } from "./terms.ts";

function isWordChar(ch: string): boolean {
  return (ch >= "a" && ch <= "z") || (ch >= "A" && ch <= "Z") || (ch >= "0" && ch <= "9") || ch === "_";
}

/**
 * program := (atom (":-" literal ("," literal)*)? "." | "?-" atom ".")*
 * literal := "not" atom | atom | term "!=" term
 * atom    := name "(" term ("," term)* ")"
 * A term that starts with a capital or an underscore is a variable; `%` starts a comment.
 */
class Parser {
  private readonly text: string;
  private pos = 0;
  private anonymous = 0;
  private readonly arities = new Map<string, number>();

  constructor(text: string) {
    this.text = text;
  }

  program(): Program {
    const rules: Rule[] = [];
    const queries: Atom[] = [];
    while (this.peek() !== "") {
      let ending = "'.'";
      if (this.eat("?-")) {
        queries.push(this.atom());
      } else {
        const line = this.position(this.pos)[0];
        const head = this.atom();
        const body: Literal[] = [];
        if (this.eat(":-")) {
          do {
            body.push(this.literal());
          } while (this.eat(","));
          ending = "',' or '.'";
        }
        rules.push({ head, body, line });
      }
      this.expect(".", ending);
    }
    return { rules, queries };
  }

  private position(at: number): [number, number] {
    const before = this.text.slice(0, at).split("\n");
    return [before.length, before[before.length - 1].length + 1];
  }

  private fail(message: string, at: number): never {
    const [line, column] = this.position(at);
    throw new DatalogSyntaxError(message, line, column);
  }

  /** The next character after blanks and comments, or "" at the end. */
  private peek(): string {
    while (this.pos < this.text.length) {
      const ch = this.text[this.pos];
      if (ch === "%") {
        while (this.pos < this.text.length && this.text[this.pos] !== "\n") {
          this.pos++;
        }
      } else if (ch === " " || ch === "\n" || ch === "\t") {
        this.pos++;
      } else {
        return ch;
      }
    }
    return "";
  }

  private eat(symbol: string): boolean {
    this.peek();
    if (!this.text.startsWith(symbol, this.pos)) {
      return false;
    }
    this.pos += symbol.length;
    return true;
  }

  private expect(symbol: string, what: string): void {
    if (!this.eat(symbol)) {
      const found = this.peek();
      this.fail(`expected ${what} but found ${found === "" ? "the end of the text" : `'${found}'`}`, this.pos);
    }
  }

  /** The run of letters, digits and underscores at the next position: "" if there is none. */
  private word(): string {
    this.peek();
    const start = this.pos;
    while (this.pos < this.text.length && isWordChar(this.text[this.pos])) {
      this.pos++;
    }
    return this.text.slice(start, this.pos);
  }

  private literal(): Literal {
    this.peek();
    const start = this.pos;
    const first = this.word();
    if (first === "not" && this.peek() !== "(") {
      return { kind: "negative", atom: this.atom() };
    }
    const isAtom = this.peek() === "(";
    this.pos = start;
    if (isAtom) {
      return { kind: "positive", atom: this.atom() };
    }
    const left = this.term();
    this.expect("!=", "'(' or '!='");
    return { kind: "distinct", left, right: this.term() };
  }

  private atom(): Atom {
    this.peek();
    const start = this.pos;
    const predicate = this.word();
    if (predicate === "" || predicate[0] < "a" || predicate[0] > "z") {
      this.fail("expected a predicate name", start);
    }
    this.expect("(", "'('");
    const args: Term[] = [];
    do {
      args.push(this.term());
    } while (this.eat(","));
    this.expect(")", "',' or ')'");
    const known = this.arities.get(predicate) ?? args.length;
    if (known !== args.length) {
      this.fail(`${predicate} has ${args.length} argument(s) here but had ${known} before`, start);
    }
    this.arities.set(predicate, known);
    return { predicate, args };
  }

  private term(): Term {
    const text = this.word();
    if (text === "") {
      this.fail("expected a term", this.pos);
    }
    if (text === "_") {
      this.anonymous++;
      return { kind: "var", name: `${ANONYMOUS}${this.anonymous}` };
    }
    return (text[0] >= "A" && text[0] <= "Z") || text[0] === "_" ? { kind: "var", name: text } : { kind: "const", value: text };
  }
}

export function parseProgram(text: string): Program {
  return new Parser(text).program();
}
