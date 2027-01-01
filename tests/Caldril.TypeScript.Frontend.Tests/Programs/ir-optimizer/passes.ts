import { Cfg } from "./cfg.ts";
import { applyBinary, mapOperands, operandsOf } from "./ir.ts";
import type { Func, Instr, Operand } from "./ir.ts";

/** What is known of a variable at a point: its one value, or that it varies. Unlisted: not assigned yet. */
type Fact = number | "varying";
type Facts = Map<string, Fact>;

export class RoundStats {
  constants = 0;
  folded = 0;
  branches = 0;
  copies = 0;
  dead = 0;
  blocks = 0;

  get total(): number {
    return this.constants + this.folded + this.branches + this.copies + this.dead + this.blocks;
  }
}

function factOf(operand: Operand, facts: Facts): Fact {
  return operand.kind === "const" ? operand.value : (facts.get(operand.name) ?? "varying");
}

function transfer(instr: Instr, facts: Facts): void {
  if (instr.kind === "move") {
    facts.set(instr.dest, factOf(instr.src, facts));
  } else if (instr.kind === "binary") {
    const left = factOf(instr.left, facts);
    const right = factOf(instr.right, facts);
    const value = typeof left === "number" && typeof right === "number" ? applyBinary(instr.op, left, right) : undefined;
    facts.set(instr.dest, value ?? "varying");
  }
}

/** Meets the facts leaving a predecessor into a block's entry facts. Returns whether they changed. */
function meet(into: Facts, from: Facts): boolean {
  let changed = false;
  for (const [name, fact] of from) {
    const known = into.get(name);
    if (known !== fact && known !== "varying") {
      into.set(name, known === undefined ? fact : "varying");
      changed = true;
    }
  }
  return changed;
}

/** Whether removing the instruction could hide a division by zero. */
function mayTrap(instr: Instr): boolean {
  const divides = instr.kind === "binary" && (instr.op === "/" || instr.op === "%");
  return divides && !(instr.right.kind === "const" && instr.right.value !== 0);
}

export class Optimizer {
  private readonly func: Func;
  private stats = new RoundStats();

  constructor(func: Func) {
    this.func = func;
  }

  /** Runs all passes round after round until a round changes nothing. Returns the rounds that did. */
  run(): RoundStats[] {
    const rounds: RoundStats[] = [];
    for (;;) {
      this.stats = new RoundStats();
      this.propagateConstants();
      this.propagateCopies();
      this.eliminateDeadCode();
      this.removeUnreachable();
      if (this.stats.total === 0) {
        return rounds;
      }
      rounds.push(this.stats);
    }
  }

  /** The facts at the entry of every block that control can reach, by iteration to a fixed point. */
  private analyse(): Map<string, Facts> {
    const entry = new Map<string, Facts>();
    entry.set(this.func.entry, new Map(this.func.params.map((name): [string, Fact] => [name, "varying"])));
    const work = [this.func.entry];
    while (work.length > 0) {
      const block = this.func.block(work.pop() ?? this.func.entry);
      const start = entry.get(block.label);
      const facts: Facts = start === undefined ? new Map() : new Map(start);
      block.instrs.forEach((instr) => transfer(instr, facts));
      for (const next of block.successors) {
        const known = entry.get(next);
        if (known === undefined) {
          entry.set(next, new Map(facts));
          work.push(next);
        } else if (meet(known, facts)) {
          work.push(next);
        }
      }
    }
    return entry;
  }

  /** Replaces operands of known value, folds operations on constants and decides constant branches. */
  private propagateConstants(): void {
    const stats = this.stats;
    for (const [label, entry] of this.analyse()) {
      const block = this.func.block(label);
      const facts: Facts = new Map(entry);
      const known = (operand: Operand): Operand => {
        const fact = factOf(operand, facts);
        if (operand.kind === "const" || fact === "varying") {
          return operand;
        }
        stats.constants++;
        return { kind: "const", value: fact };
      };
      block.instrs = block.instrs.map((instr) => {
        let result = mapOperands(instr, known);
        if (result.kind === "binary" && result.left.kind === "const" && result.right.kind === "const") {
          const value = applyBinary(result.op, result.left.value, result.right.value);
          if (value !== undefined) {
            stats.folded++;
            result = { kind: "move", dest: result.dest, src: { kind: "const", value } };
          }
        } else if (result.kind === "branch" && result.cond.kind === "const") {
          stats.branches++;
          result = { kind: "jump", target: result.cond.value !== 0 ? result.ifTrue : result.ifFalse };
        }
        transfer(result, facts);
        return result;
      });
    }
  }

  /** Within a block, reads of a copy `x = y` read `y` instead, until either name is assigned again. */
  private propagateCopies(): void {
    const stats = this.stats;
    for (const block of this.func.blocks.values()) {
      const copies = new Map<string, string>();
      const original = (operand: Operand): Operand => {
        const source = operand.kind === "var" ? copies.get(operand.name) : undefined;
        if (source === undefined) {
          return operand;
        }
        stats.copies++;
        return { kind: "var", name: source };
      };
      block.instrs = block.instrs.map((instr) => {
        const result = mapOperands(instr, original);
        if (result.kind === "move" || result.kind === "binary") {
          for (const [copy, source] of Array.from(copies)) {
            if (copy === result.dest || source === result.dest) {
              copies.delete(copy);
            }
          }
          if (result.kind === "move" && result.src.kind === "var" && result.src.name !== result.dest) {
            copies.set(result.dest, result.src.name);
          }
        }
        return result;
      });
    }
  }

  /** Removes assignments to names that no instruction reads, unless they could trap. */
  private eliminateDeadCode(): void {
    const blocks = [...this.func.blocks.values()];
    const read = new Set<string>();
    for (const operand of blocks.flatMap((block) => block.instrs.flatMap(operandsOf))) {
      if (operand.kind === "var") {
        read.add(operand.name);
      }
    }
    for (const block of blocks) {
      const before = block.instrs.length;
      block.instrs = block.instrs.filter((instr) => {
        const assigns = instr.kind === "move" || instr.kind === "binary";
        return !assigns || read.has(instr.dest) || mayTrap(instr);
      });
      this.stats.dead += before - block.instrs.length;
    }
  }

  private removeUnreachable(): void {
    const reachable = new Cfg(this.func).reachable();
    for (const label of [...this.func.blocks.keys()]) {
      if (!reachable.has(label)) {
        this.func.blocks.delete(label);
        this.stats.blocks++;
      }
    }
  }
}
