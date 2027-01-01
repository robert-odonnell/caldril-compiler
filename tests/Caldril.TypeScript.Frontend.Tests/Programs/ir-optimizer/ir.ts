export type Operand =
  | { readonly kind: "const"; readonly value: number }
  | { readonly kind: "var"; readonly name: string };

export type BinaryOp = "+" | "-" | "*" | "/" | "%" | "<" | "==";

/** Three-address instructions. The last three kinds end a block. */
export type Instr =
  | { readonly kind: "move"; readonly dest: string; readonly src: Operand }
  | { readonly kind: "binary"; readonly dest: string; readonly op: BinaryOp; readonly left: Operand; readonly right: Operand }
  | { readonly kind: "jump"; readonly target: string }
  | { readonly kind: "branch"; readonly cond: Operand; readonly ifTrue: string; readonly ifFalse: string }
  | { readonly kind: "return"; readonly value: Operand };

export class IrError extends Error {
  readonly line: number;
  readonly column: number;

  constructor(message: string, line: number, column: number) {
    super(message);
    this.name = "IrError";
    this.line = line;
    this.column = column;
  }
}

export function unreachable(_value: never): never {
  throw new Error("unreachable");
}

const OPERATIONS: Record<BinaryOp, (a: number, b: number) => number> = {
  "+": (a, b) => a + b,
  "-": (a, b) => a - b,
  "*": (a, b) => a * b,
  "/": (a, b) => Math.trunc(a / b),
  "%": (a, b) => a % b,
  "<": (a, b) => (a < b ? 1 : 0),
  "==": (a, b) => (a === b ? 1 : 0),
};

/** Integer arithmetic, shared by the folder and the interpreter. Division by zero has no value. */
export function applyBinary(op: BinaryOp, a: number, b: number): number | undefined {
  if ((op === "/" || op === "%") && b === 0) {
    return undefined;
  }
  const value = OPERATIONS[op](a, b);
  return value === 0 ? 0 : value;
}

export const isTerminator = (instr: Instr): boolean => instr.kind === "jump" || instr.kind === "branch" || instr.kind === "return";

/** The same instruction reading operands rewritten by `each`. */
export function mapOperands(instr: Instr, each: (operand: Operand) => Operand): Instr {
  switch (instr.kind) {
    case "move":
      return { ...instr, src: each(instr.src) };
    case "binary":
      return { ...instr, left: each(instr.left), right: each(instr.right) };
    case "return":
      return { ...instr, value: each(instr.value) };
    case "branch":
      return { ...instr, cond: each(instr.cond) };
    case "jump":
      return instr;
    default:
      return unreachable(instr);
  }
}

export function operandsOf(instr: Instr): Operand[] {
  const operands: Operand[] = [];
  mapOperands(instr, (operand) => {
    operands.push(operand);
    return operand;
  });
  return operands;
}

const showOperand = (operand: Operand): string => (operand.kind === "const" ? String(operand.value) : operand.name);

function show(instr: Instr): string {
  switch (instr.kind) {
    case "move":
      return `${instr.dest} = ${showOperand(instr.src)}`;
    case "binary":
      return `${instr.dest} = ${showOperand(instr.left)} ${instr.op} ${showOperand(instr.right)}`;
    case "jump":
      return `goto ${instr.target}`;
    case "branch":
      return `br ${showOperand(instr.cond)}, ${instr.ifTrue}, ${instr.ifFalse}`;
    case "return":
      return `ret ${showOperand(instr.value)}`;
    default:
      return unreachable(instr);
  }
}

export class Block {
  readonly label: string;
  instrs: Instr[];

  constructor(label: string, instrs: Instr[]) {
    this.label = label;
    this.instrs = instrs;
  }

  get successors(): string[] {
    const end = this.instrs.at(-1);
    if (end !== undefined && end.kind === "branch") {
      return end.ifTrue === end.ifFalse ? [end.ifTrue] : [end.ifTrue, end.ifFalse];
    }
    return end !== undefined && end.kind === "jump" ? [end.target] : [];
  }

  toString(): string {
    return `${this.label}: ${this.instrs.map(show).join("; ")}`;
  }
}

/** A function: its blocks in layout order, the first of them the entry. */
export class Func {
  readonly name: string;
  readonly params: readonly string[];
  readonly entry: string;
  readonly blocks = new Map<string, Block>();

  constructor(name: string, params: readonly string[], blocks: readonly Block[]) {
    this.name = name;
    this.params = params;
    this.entry = blocks.length > 0 ? blocks[0].label : "";
    for (const block of blocks) {
      this.blocks.set(block.label, block);
    }
  }

  get size(): number {
    return [...this.blocks.values()].reduce((count, block) => count + block.instrs.length, 0);
  }

  block(label: string): Block {
    const found = this.blocks.get(label);
    if (found === undefined) {
      throw new Error(`no block '${label}' in ${this.name}`);
    }
    return found;
  }

  /** The text the parser reads back: a header line, then one line per block. */
  listing(): string[] {
    return [`func ${this.name}(${this.params.join(", ")})`, ...[...this.blocks.values()].map((block) => `  ${block}`)];
  }
}
