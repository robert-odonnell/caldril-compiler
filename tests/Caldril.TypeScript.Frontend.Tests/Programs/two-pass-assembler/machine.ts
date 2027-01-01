import { hex } from "./isa.ts";
import type { InstructionSet, Mnemonic } from "./isa.ts";

/** The machine stopped for a reason other than HLT. */
export class MachineFault extends Error {
  readonly pc: number;
  readonly cycles: number;

  constructor(message: string, pc: number, cycles: number) {
    super(message);
    this.name = "MachineFault";
    this.pc = pc;
    this.cycles = cycles;
  }
}

/** What an instruction does with its operand: the address (or immediate), and a way to read the value there. */
type Microcode = (operand: number, value: () => number) => void;

export class Machine {
  readonly memory: number[];
  a = 0;
  x = 0;
  pc = 0;
  /** The stack grows down from the top of memory. */
  sp: number;
  zero = false;
  negative = false;
  carry = false;
  cycles = 0;
  private halted = false;
  private readonly isa: InstructionSet;
  private readonly microcode: Map<Mnemonic, Microcode>;

  constructor(isa: InstructionSet, memorySize: number = 1024) {
    this.isa = isa;
    this.memory = new Array<number>(memorySize).fill(0);
    this.sp = memorySize;
    const jumpIf = (taken: () => boolean): Microcode => (target) => {
      if (taken()) this.pc = target;
    };
    this.microcode = new Map<Mnemonic, Microcode>([
      ["NOP", () => {}],
      ["HLT", () => { this.halted = true; }],
      ["LDA", (_, value) => { this.a = this.flags(value()); }],
      ["LDX", (_, value) => { this.x = this.flags(value()); }],
      ["STA", (address) => this.write(address, this.a)],
      ["STX", (address) => this.write(address, this.x)],
      ["ADD", (_, value) => { this.a = this.arithmetic(this.a + value()); }],
      ["SUB", (_, value) => { this.a = this.arithmetic(this.a - value()); }],
      ["CMP", (_, value) => { this.arithmetic(this.a - value()); }],
      ["INX", () => { this.x = this.flags((this.x + 1) & 0xff); }],
      ["DEX", () => { this.x = this.flags((this.x - 1) & 0xff); }],
      ["JMP", jumpIf(() => true)],
      ["JZ", jumpIf(() => this.zero)],
      ["JNZ", jumpIf(() => !this.zero)],
      ["JC", jumpIf(() => this.carry)],
      ["JNC", jumpIf(() => !this.carry)],
      // The return address is pushed as two bytes, low byte at the lower address.
      ["CALL", (target) => { this.sp -= 2; this.write(this.sp, this.pc & 0xff); this.write(this.sp + 1, this.pc >> 8); this.pc = target; }],
      ["RET", () => { this.sp += 2; this.pc = this.read(this.sp - 2) | (this.read(this.sp - 1) << 8); }],
    ]);
  }

  load(origin: number, bytes: readonly number[]): void {
    if (origin + bytes.length > this.memory.length) throw this.fault(`the image does not fit in ${this.memory.length} bytes`);
    bytes.forEach((byte, offset) => {
      this.memory[origin + offset] = byte;
    });
  }

  /** Runs from the entry point until HLT. */
  run(entry: number, cycleLimit: number): void {
    this.pc = entry;
    this.halted = false;
    while (this.running()) {
      if (this.cycles >= cycleLimit) throw this.fault(`cycle limit of ${cycleLimit} reached`);
      this.step();
    }
  }

  private running(): boolean { return !this.halted; }

  read(address: number): number {
    if (address < 0 || address >= this.memory.length) throw this.fault(`read outside memory at $${hex(address, 4)}`);
    return this.memory[address];
  }

  toString(): string {
    const flags = `${this.zero ? "Z" : "-"}${this.negative ? "N" : "-"}${this.carry ? "C" : "-"}`;
    return `A=${hex(this.a, 2)} X=${hex(this.x, 2)} SP=${hex(this.sp, 4)} PC=${hex(this.pc, 4)} flags=${flags} cycles=${this.cycles}`;
  }

  private fault(message: string): MachineFault {
    return new MachineFault(message, this.pc, this.cycles);
  }

  private write(address: number, value: number): void {
    if (address < 0 || address >= this.memory.length) throw this.fault(`write outside memory at $${hex(address, 4)}`);
    this.memory[address] = value;
  }

  private fetch(): number {
    if (this.pc >= this.memory.length) throw this.fault(`program counter $${hex(this.pc, 4)} is outside memory`);
    this.pc += 1;
    return this.memory[this.pc - 1];
  }

  /** Sets Z and N from a byte and returns it. */
  private flags(value: number): number {
    this.zero = value === 0;
    this.negative = value >= 0x80;
    return value;
  }

  /** The low byte of a sum or difference; C records the carry out or the borrow. */
  private arithmetic(result: number): number {
    this.carry = result < 0 || result > 0xff;
    return this.flags(result & 0xff);
  }

  private step(): void {
    const opcode = this.isa.decode(this.fetch());
    if (opcode === undefined) throw this.fault(`illegal opcode at $${hex(this.pc - 1, 4)}`);
    const low = opcode.size > 1 ? this.fetch() : 0;
    const high = opcode.size > 2 ? this.fetch() : 0;
    const operand = (low | (high << 8)) + (opcode.mode === "indexed" ? this.x : 0);
    this.cycles += opcode.cycles;
    const execute = this.microcode.get(opcode.mnemonic);
    if (execute === undefined) throw this.fault(`no microcode for ${opcode.mnemonic}`);
    execute(operand, () => (opcode.mode === "immediate" ? operand : this.read(operand)));
  }
}
