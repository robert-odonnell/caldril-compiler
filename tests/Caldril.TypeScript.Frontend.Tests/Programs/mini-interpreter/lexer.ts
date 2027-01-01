export type TokenType = "number" | "string" | "name" | "keyword" | "symbol" | "eof";

export interface Token {
  type: TokenType;
  value: string;
  line: number;
}

const KEYWORDS = new Set(["let", "fn", "if", "else", "while", "return", "print", "true", "false"]);
const TWO_CHAR_SYMBOLS = ["==", "!=", "<=", ">=", "&&", "||"];

export class Lexer {
  private pos = 0;
  private line = 1;

  constructor(private readonly source: string) {}

  tokenize(): Token[] {
    const tokens: Token[] = [];
    while (true) {
      this.skipWhitespaceAndComments();
      if (this.pos >= this.source.length) {
        tokens.push({ type: "eof", value: "", line: this.line });
        return tokens;
      }
      tokens.push(this.readToken());
    }
  }

  private skipWhitespaceAndComments(): void {
    while (this.pos < this.source.length) {
      const ch = this.source.charAt(this.pos);
      if (ch === "\n") {
        this.line++;
        this.pos++;
      } else if (ch === " " || ch === "\t" || ch === "\r") {
        this.pos++;
      } else if (ch === "#") {
        while (this.pos < this.source.length && this.source.charAt(this.pos) !== "\n") {
          this.pos++;
        }
      } else {
        return;
      }
    }
  }

  private readToken(): Token {
    const start = this.pos;
    const ch = this.source.charAt(this.pos);
    if (ch >= "0" && ch <= "9") {
      while (this.pos < this.source.length && this.isDigit(this.source.charAt(this.pos))) {
        this.pos++;
      }
      return { type: "number", value: this.source.slice(start, this.pos), line: this.line };
    }
    if (this.isNameStart(ch)) {
      while (this.pos < this.source.length && (this.isNameStart(this.source.charAt(this.pos)) || this.isDigit(this.source.charAt(this.pos)))) {
        this.pos++;
      }
      const word = this.source.slice(start, this.pos);
      return { type: KEYWORDS.has(word) ? "keyword" : "name", value: word, line: this.line };
    }
    if (ch === '"') {
      this.pos++;
      while (this.pos < this.source.length && this.source.charAt(this.pos) !== '"') {
        this.pos++;
      }
      const text = this.source.slice(start + 1, this.pos);
      this.pos++;
      return { type: "string", value: text, line: this.line };
    }
    const pair = this.source.slice(this.pos, this.pos + 2);
    if (TWO_CHAR_SYMBOLS.includes(pair)) {
      this.pos += 2;
      return { type: "symbol", value: pair, line: this.line };
    }
    this.pos++;
    return { type: "symbol", value: ch, line: this.line };
  }

  private isDigit(ch: string): boolean {
    return ch >= "0" && ch <= "9";
  }

  private isNameStart(ch: string): boolean {
    return (ch >= "a" && ch <= "z") || (ch >= "A" && ch <= "Z") || ch === "_";
  }
}
