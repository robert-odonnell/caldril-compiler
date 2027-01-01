import type { Instruction, Program } from "./instructions.ts";

export class MachineFault extends Error {
  readonly pc: number;

  constructor(pc: number, message: string) {
    super(message + " at pc " + String(pc));
    this.name = "MachineFault";
    this.pc = pc;
  }
}

export interface RunResult {
  readonly output: readonly number[];
  readonly steps: number;
  readonly maxDepth: number;
  readonly maxCalls: number;
}

interface Frame {
  readonly returnTo: number;
  readonly slots: number[];
}

export class Machine {
  private readonly program: Program;
  private readonly stepLimit: number;
  private stack: number[] = [];
  private frames: Frame[] = [];
  private output: number[] = [];
  private pc = 0;
  private steps = 0;
  private maxDepth = 0;
  private maxCalls = 0;

  constructor(program: Program, stepLimit: number) {
    this.program = program;
    this.stepLimit = stepLimit;
  }

  run(): RunResult {
    this.stack = [];
    this.frames = [{ returnTo: -1, slots: new Array<number>(16).fill(0) }];
    this.output = [];
    this.pc = 0;
    this.steps = 0;
    this.maxDepth = 0;
    this.maxCalls = 1;
    const code = this.program.instructions;
    let running = true;
    while (running) {
      if (this.pc < 0 || this.pc >= code.length) {
        throw new MachineFault(this.pc, "ran off the program");
      }
      if (this.steps >= this.stepLimit) {
        throw new MachineFault(this.pc, "step limit of " + String(this.stepLimit) + " reached");
      }
      this.steps++;
      running = this.step(code[this.pc]);
    }
    return {
      output: this.output,
      steps: this.steps,
      maxDepth: this.maxDepth,
      maxCalls: this.maxCalls,
    };
  }

  private push(value: number): void {
    this.stack.push(value);
    if (this.stack.length > this.maxDepth) {
      this.maxDepth = this.stack.length;
    }
  }

  private pop(): number {
    if (this.stack.length === 0) {
      throw new MachineFault(this.pc, "stack underflow");
    }
    const value = this.stack[this.stack.length - 1];
    this.stack.length = this.stack.length - 1;
    return value;
  }

  private frame(): Frame {
    return this.frames[this.frames.length - 1];
  }

  private binary(apply: (left: number, right: number) => number): void {
    const right = this.pop();
    const left = this.pop();
    this.push(apply(left, right));
  }

  private step(instruction: Instruction): boolean {
    let next = this.pc + 1;
    switch (instruction.op) {
      case "push":
        this.push(instruction.operand);
        break;
      case "pop":
        this.pop();
        break;
      case "dup": {
        const top = this.pop();
        this.push(top);
        this.push(top);
        break;
      }
      case "swap": {
        const first = this.pop();
        const second = this.pop();
        this.push(first);
        this.push(second);
        break;
      }
      case "add":
        this.binary((a, b) => a + b);
        break;
      case "sub":
        this.binary((a, b) => a - b);
        break;
      case "mul":
        this.binary((a, b) => a * b);
        break;
      case "div":
      case "mod": {
        const divisor = this.pop();
        const dividend = this.pop();
        if (divisor === 0) {
          throw new MachineFault(this.pc, "division by zero");
        }
        if (instruction.op === "div") {
          this.push(Math.trunc(dividend / divisor));
        } else {
          this.push(dividend % divisor);
        }
        break;
      }
      case "neg":
        this.push(0 - this.pop());
        break;
      case "eq":
        this.binary((a, b) => (a === b ? 1 : 0));
        break;
      case "lt":
        this.binary((a, b) => (a < b ? 1 : 0));
        break;
      case "gt":
        this.binary((a, b) => (a > b ? 1 : 0));
        break;
      case "not":
        this.push(this.pop() === 0 ? 1 : 0);
        break;
      case "jmp":
        next = instruction.operand;
        break;
      case "jz":
        if (this.pop() === 0) {
          next = instruction.operand;
        }
        break;
      case "jnz":
        if (this.pop() !== 0) {
          next = instruction.operand;
        }
        break;
      case "load":
        this.push(this.frame().slots[instruction.operand]);
        break;
      case "store":
        this.frame().slots[instruction.operand] = this.pop();
        break;
      case "call":
        if (this.frames.length >= 64) {
          throw new MachineFault(this.pc, "call depth exceeded");
        }
        this.frames.push({ returnTo: next, slots: new Array<number>(16).fill(0) });
        if (this.frames.length > this.maxCalls) {
          this.maxCalls = this.frames.length;
        }
        next = instruction.operand;
        break;
      case "ret": {
        if (this.frames.length === 1) {
          throw new MachineFault(this.pc, "return outside a call");
        }
        next = this.frame().returnTo;
        this.frames.length = this.frames.length - 1;
        break;
      }
      case "print":
        this.output.push(this.pop());
        break;
      case "halt":
        return false;
    }
    this.pc = next;
    return true;
  }
}
