export type Opcode =
  | "push"
  | "pop"
  | "dup"
  | "swap"
  | "add"
  | "sub"
  | "mul"
  | "div"
  | "mod"
  | "neg"
  | "eq"
  | "lt"
  | "gt"
  | "not"
  | "jmp"
  | "jz"
  | "jnz"
  | "load"
  | "store"
  | "call"
  | "ret"
  | "print"
  | "halt";

export interface Instruction {
  readonly op: Opcode;
  readonly operand: number;
  readonly line: number;
}

export interface Program {
  readonly instructions: readonly Instruction[];
  readonly labels: ReadonlyMap<string, number>;
}

const OPERAND_KINDS = new Map<Opcode, "none" | "number" | "label" | "slot">([
  ["push", "number"],
  ["pop", "none"],
  ["dup", "none"],
  ["swap", "none"],
  ["add", "none"],
  ["sub", "none"],
  ["mul", "none"],
  ["div", "none"],
  ["mod", "none"],
  ["neg", "none"],
  ["eq", "none"],
  ["lt", "none"],
  ["gt", "none"],
  ["not", "none"],
  ["jmp", "label"],
  ["jz", "label"],
  ["jnz", "label"],
  ["load", "slot"],
  ["store", "slot"],
  ["call", "label"],
  ["ret", "none"],
  ["print", "none"],
  ["halt", "none"],
]);

export function operandKind(op: Opcode): "none" | "number" | "label" | "slot" {
  const kind = OPERAND_KINDS.get(op);
  if (kind === undefined) {
    throw new Error("unknown opcode " + op);
  }
  return kind;
}

export function isOpcode(word: string): word is Opcode {
  for (const op of OPERAND_KINDS.keys()) {
    if (op === word) {
      return true;
    }
  }
  return false;
}

export function describe(instruction: Instruction): string {
  const kind = operandKind(instruction.op);
  if (kind === "none") {
    return instruction.op;
  }
  return instruction.op + " " + String(instruction.operand);
}
