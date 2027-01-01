export type Mode = "implied" | "immediate" | "absolute" | "indexed";

export type Mnemonic =
  | "NOP" | "HLT" | "RET" | "INX" | "DEX" | "LDA" | "LDX" | "STA" | "STX"
  | "ADD" | "SUB" | "CMP" | "JMP" | "JZ" | "JNZ" | "JC" | "JNC" | "CALL";

export interface Opcode {
  readonly code: number;
  readonly mnemonic: Mnemonic;
  readonly mode: Mode;
  /** Bytes of the whole instruction: the opcode and its operand. */
  readonly size: number;
  readonly cycles: number;
}

/** The instruction set of the ACC-8: an accumulator A, an index register X, 16-bit addresses. */
const ROWS: readonly (readonly [number, Mnemonic, Mode])[] = [
  [0x00, "NOP", "implied"], [0x01, "HLT", "implied"], [0x02, "RET", "implied"], [0x03, "INX", "implied"],
  [0x04, "DEX", "implied"], [0x10, "LDA", "immediate"], [0x11, "LDA", "absolute"], [0x12, "LDA", "indexed"],
  [0x14, "LDX", "immediate"], [0x15, "LDX", "absolute"],
  [0x19, "STA", "absolute"], [0x1a, "STA", "indexed"], [0x1d, "STX", "absolute"],
  [0x20, "ADD", "immediate"], [0x21, "ADD", "absolute"], [0x22, "ADD", "indexed"],
  [0x24, "SUB", "immediate"], [0x25, "SUB", "absolute"], [0x26, "SUB", "indexed"],
  [0x28, "CMP", "immediate"], [0x29, "CMP", "absolute"], [0x2a, "CMP", "indexed"],
  [0x30, "JMP", "absolute"], [0x31, "JZ", "absolute"], [0x32, "JNZ", "absolute"],
  [0x33, "JC", "absolute"], [0x34, "JNC", "absolute"], [0x38, "CALL", "absolute"],
];

export function hex(value: number, digits: number): string {
  return value.toString(16).toUpperCase().padStart(digits, "0");
}

function formatInstruction(opcode: Opcode, operand: number): string {
  if (opcode.mode === "implied") return opcode.mnemonic;
  if (opcode.mode === "immediate") return `${opcode.mnemonic} #$${hex(operand, 2)}`;
  return `${opcode.mnemonic} $${hex(operand, 4)}${opcode.mode === "indexed" ? ",X" : ""}`;
}

export class InstructionSet {
  private readonly byCode = new Map<number, Opcode>();
  private readonly byForm = new Map<string, Opcode>();
  private readonly mnemonics = new Set<string>();

  constructor() {
    for (const [code, mnemonic, mode] of ROWS) {
      const size = mode === "implied" ? 1 : mode === "immediate" ? 2 : 3;
      const extra = (mode === "indexed" ? 1 : 0) + (mnemonic === "CALL" || mnemonic === "RET" ? 2 : 0);
      const opcode: Opcode = { code, mnemonic, mode, size, cycles: size + extra };
      this.byCode.set(code, opcode);
      this.byForm.set(`${mnemonic} ${mode}`, opcode);
      this.mnemonics.add(mnemonic);
    }
  }

  has(mnemonic: string): boolean {
    return this.mnemonics.has(mnemonic);
  }

  find(mnemonic: string, mode: Mode): Opcode | undefined {
    return this.byForm.get(`${mnemonic} ${mode}`);
  }

  decode(code: number): Opcode | undefined {
    return this.byCode.get(code);
  }

  /** Source text that assembles back to exactly these bytes. A byte that is no instruction becomes data. */
  disassemble(origin: number, bytes: readonly number[]): string[] {
    const lines = [`.org $${hex(origin, 4)}`];
    let at = 0;
    while (at < bytes.length) {
      const opcode = this.decode(bytes[at]);
      if (opcode === undefined || at + opcode.size > bytes.length) {
        lines.push(`.byte $${hex(bytes[at], 2)}`);
        at += 1;
        continue;
      }
      const operand = opcode.size === 3 ? bytes[at + 1] | (bytes[at + 2] << 8) : opcode.size === 2 ? bytes[at + 1] : 0;
      lines.push(formatInstruction(opcode, operand));
      at += opcode.size;
    }
    return lines;
  }
}
