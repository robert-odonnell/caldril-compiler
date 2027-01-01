import { TokenCursor, evaluate } from "./expr.ts";
import type { Expr } from "./expr.ts";
import { hex } from "./isa.ts";
import type { InstructionSet, Mode, Opcode } from "./isa.ts";
import { AsmError, tokenize } from "./lexer.ts";
export interface AsmProblem { readonly name: string; readonly message: string; readonly line: number }

type Statement =
  | { readonly kind: "instruction"; readonly opcode: Opcode; readonly operand: Expr | undefined }
  | { readonly kind: "data"; readonly width: number; readonly values: readonly Expr[] }
  | { readonly kind: "org"; readonly address: number }
  | { readonly kind: "none" };

/** A source line after pass 1: parsed, and placed at an address. */
interface Placed {
  readonly line: number;
  readonly source: string;
  readonly address: number;
  readonly statement: Statement;
}

export interface Assembly {
  readonly origin: number; // the address of the first byte; gaps left by .org are zero
  readonly bytes: readonly number[];
  /** Line number, address, bytes and source text of every line that is not blank. */
  readonly listing: readonly string[];
  readonly symbols: ReadonlyMap<string, number>;
  readonly errors: readonly AsmProblem[];
}

/** The little-endian bytes of a value. A negative value is stored in two's complement. */
function toBytes(value: number, width: number, line: number): number[] {
  const limit = width === 1 ? 0x100 : 0x10000;
  if (value < -limit / 2 || value >= limit) {
    throw new AsmError(line, `operand ${value} is out of range for ${width === 1 ? "a byte" : "a word"}`);
  }
  const unsigned = value < 0 ? value + limit : value;
  return width === 1 ? [unsigned] : [unsigned & 0xff, unsigned >> 8];
}

function listingRow(item: Placed, bytes: readonly number[]): string {
  const shown = bytes.slice(0, 4).map((byte) => hex(byte, 2)).join(" ");
  const column = bytes.length > 4 ? `${shown} +${bytes.length - 4}` : shown;
  return `${String(item.line).padStart(2)}  ${hex(item.address, 4)}  ${column.padEnd(16)}${item.source}`;
}

export class Assembler {
  private readonly isa: InstructionSet;
  private symbols = new Map<string, number>();
  private errors: AsmProblem[] = [];

  constructor(isa: InstructionSet) {
    this.isa = isa;
  }

  assemble(source: string): Assembly {
    this.symbols = new Map<string, number>();
    this.errors = [];
    const placed = this.firstPass(source.split("\n"));
    // Pass 2: every symbol is known now, so operands are evaluated, range-checked and encoded.
    const image = new Map<number, number>();
    const listing: string[] = [];
    for (const item of placed) {
      const encoded = this.attempt<number[]>([], () => this.encode(item.statement, item.line));
      encoded.forEach((byte, offset) => image.set(item.address + offset, byte));
      if (item.source.trim() !== "") listing.push(listingRow(item, encoded));
    }
    const addresses = Array.from(image.keys()).sort((a, b) => a - b);
    const origin = addresses.at(0) ?? 0;
    const bytes: number[] = [];
    for (let address = origin; address <= (addresses.at(-1) ?? -1); address++) {
      bytes.push(image.get(address) ?? 0);
    }
    this.errors.sort((a, b) => a.line - b.line);
    return { origin, bytes, listing, symbols: this.symbols, errors: this.errors };
  }

  /** Runs the work of one line. An AsmError is recorded, and the line then contributes the fallback. */
  private attempt<T>(fallback: T, work: () => T): T {
    try {
      return work();
    } catch (error) {
      if (!(error instanceof AsmError)) throw error;
      this.errors.push(error);
      return fallback;
    }
  }

  /** Pass 1: parses each line, gives it an address and records the labels, so later lines can be referred to. */
  private firstPass(lines: readonly string[]): Placed[] {
    const placed: Placed[] = [];
    let address = 0;
    lines.forEach((source, index) => {
      const line = index + 1;
      const here = address;
      const parse = (): Statement => this.parseLine(new TokenCursor(tokenize(source, line), line), here);
      const statement = this.attempt<Statement>({ kind: "none" }, parse);
      if (statement.kind === "org") address = statement.address;
      placed.push({ line, source, address, statement });
      if (statement.kind === "instruction") address += statement.opcode.size;
      if (statement.kind === "data") address += statement.width * statement.values.length;
    });
    return placed;
  }

  private define(name: string, value: number, line: number): void {
    const earlier = this.symbols.get(name);
    if (earlier !== undefined) throw new AsmError(line, `duplicate label ${name} (it is already $${hex(earlier, 4)})`);
    this.symbols.set(name, value);
  }

  /** line := [label ":"] [mnemonic [operand] | directive arguments] */
  private parseLine(cursor: TokenCursor, address: number): Statement {
    let head = cursor.next();
    if (head !== undefined && head.kind === "name" && cursor.accept(":")) {
      this.define(head.text, address, cursor.line);
      head = cursor.next();
    }
    if (head === undefined) return { kind: "none" };
    if (head.kind !== "name") throw cursor.fail("expected a mnemonic or a directive");
    const statement = head.text.startsWith(".") ? this.directive(head.text, cursor) : this.instruction(head.text.toUpperCase(), cursor);
    if (!cursor.done) throw cursor.fail("unexpected text after the operand");
    return statement;
  }

  private directive(name: string, cursor: TokenCursor): Statement {
    switch (name) {
      case ".org": {
        const address = evaluate(cursor.expression(), this.symbols, cursor.line);
        if (address < 0 || address > 0xffff) throw cursor.fail(`.org address ${address} is out of range`);
        return { kind: "org", address };
      }
      case ".equ": {
        const symbol = cursor.next();
        if (symbol === undefined || symbol.kind !== "name") throw cursor.fail(".equ needs a name and a value");
        this.define(symbol.text, evaluate(cursor.expression(), this.symbols, cursor.line), cursor.line);
        return { kind: "none" };
      }
      case ".byte":
      case ".word": {
        const values: Expr[] = [];
        do {
          const text = name === ".byte" ? cursor.acceptString() : undefined;
          if (text === undefined) values.push(cursor.expression());
          else for (const ch of text) values.push({ kind: "number", value: ch.codePointAt(0) ?? 0 });
        } while (cursor.accept(","));
        return { kind: "data", width: name === ".byte" ? 1 : 2, values };
      }
      default:
        throw cursor.fail(`unknown directive ${name}`);
    }
  }

  /** The addressing mode follows from the operand's syntax alone, so pass 1 knows every size. */
  private instruction(mnemonic: string, cursor: TokenCursor): Statement {
    if (!this.isa.has(mnemonic)) throw cursor.fail(`unknown mnemonic ${mnemonic}`);
    let mode: Mode = "implied";
    let operand: Expr | undefined;
    if (!cursor.done) {
      mode = cursor.accept("#") ? "immediate" : "absolute";
      operand = cursor.expression();
      if (mode === "absolute" && cursor.accept(",")) {
        const register = cursor.next();
        const isX = register !== undefined && register.kind === "name" && register.text.toUpperCase() === "X";
        if (!isX) throw cursor.fail("only X can index an address");
        mode = "indexed";
      }
    }
    const opcode = this.isa.find(mnemonic, mode);
    if (opcode === undefined) throw cursor.fail(`${mnemonic} has no ${mode} form`);
    return { kind: "instruction", opcode, operand };
  }

  private encode(statement: Statement, line: number): number[] {
    switch (statement.kind) {
      case "instruction": {
        const { opcode, operand } = statement;
        if (operand === undefined) return [opcode.code];
        return [opcode.code, ...toBytes(evaluate(operand, this.symbols, line), opcode.size - 1, line)];
      }
      case "data":
        return statement.values.flatMap((value) => toBytes(evaluate(value, this.symbols, line), statement.width, line));
      case "org":
      case "none":
        return [];
      default: {
        const unreachable: never = statement;
        return unreachable;
      }
    }
  }
}
