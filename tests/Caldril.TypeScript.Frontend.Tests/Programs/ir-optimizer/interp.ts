import { applyBinary, unreachable } from "./ir.ts";
import type { Func, Operand } from "./ir.ts";

export class IrRuntimeError extends Error {
  readonly block: string;

  constructor(message: string, block: string) {
    super(message);
    this.name = "IrRuntimeError";
    this.block = block;
  }
}

function fail(message: string, block: string): never {
  throw new IrRuntimeError(message, block);
}

/** Runs a function on its arguments. Returns its result and the number of instructions executed. */
export function execute(func: Func, args: readonly number[], limit: number): [number, number] {
  if (args.length !== func.params.length) {
    fail(`${func.name} expects ${func.params.length} argument(s) but got ${args.length}`, func.entry);
  }
  const values = new Map<string, number>();
  func.params.forEach((name, index) => values.set(name, args[index]));
  let block = func.block(func.entry);
  let at = 0;
  const read = (operand: Operand): number =>
    operand.kind === "const" ? operand.value : (values.get(operand.name) ?? fail(`'${operand.name}' is read before it is assigned`, block.label));
  for (let steps = 1; steps <= limit; steps++) {
    const instr = block.instrs[at];
    at++;
    switch (instr.kind) {
      case "move":
        values.set(instr.dest, read(instr.src));
        break;
      case "binary":
        values.set(instr.dest, applyBinary(instr.op, read(instr.left), read(instr.right)) ?? fail("division by zero", block.label));
        break;
      case "jump":
      case "branch":
        block = func.block(instr.kind === "jump" ? instr.target : read(instr.cond) !== 0 ? instr.ifTrue : instr.ifFalse);
        at = 0;
        break;
      case "return":
        return [read(instr.value), steps];
      default:
        return unreachable(instr);
    }
  }
  return fail(`step limit of ${limit} exceeded`, block.label);
}
