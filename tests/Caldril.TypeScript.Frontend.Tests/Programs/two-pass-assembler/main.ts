import { Assembler } from "./assembler.ts";
import type { Assembly } from "./assembler.ts";
import { InstructionSet, hex } from "./isa.ts";
import { Machine, MachineFault } from "./machine.ts";

/** Each program leaves its answer in the memory cell named by the second element. */
const programs: readonly (readonly [string, string, string])[] = [
  ["sum-array", "total", `; sum the bytes of a table, last to first
        .equ COUNT 6
        .org $0010
start:  LDX #COUNT
        LDA #0
loop:   ADD table-1,X        ; X runs from COUNT down to 1
        DEX
        JNZ loop
        STA total
        HLT
table:  .byte 12, 7, 30, 5, 41, 9
total:  .byte 0`],
  ["multiply", "product", `start:  LDA #0                ; 13 * 17 by repeated addition
        LDX rhs              ; the counter
        JZ done
again:  ADD lhs
        DEX
        JNZ again
done:   STA product
        HLT
lhs:    .byte 13
rhs:    .byte 17
product: .byte 0`],
  ["string-length", "length", `        .org $0100
start:  LDX #0
next:   LDA text,X
        JZ done
        INX
        JMP next
done:   STX length
        HLT
text:   .byte "two-pass assembler", 0
length: .byte 0`],
  ["subroutine", "result", `        .org $0040
start:  LDA #7
        CALL triple
        CALL triple
        STA result           ; 7 * 3 * 3
        HLT
triple: STA scratch
        ADD scratch
        ADD scratch
        RET
vectors: .word start, triple, -2
scratch: .byte 0
result: .byte 0`],
];

const isa = new InstructionSet();
const assembler = new Assembler(isa);

function assembled(name: string, source: string): Assembly {
  const assembly = assembler.assemble(source);
  if (assembly.errors.length > 0) throw new Error(`${name} does not assemble`);
  return assembly;
}

for (const [name, cell, source] of programs) {
  const assembly = assembled(name, source);
  if (name === "sum-array") {
    console.log(`-- listing of ${name}`);
    for (const row of assembly.listing) console.log(row);
  }
  const disassembly = isa.disassemble(assembly.origin, assembly.bytes);
  const again = assembled(`the disassembly of ${name}`, disassembly.join("\n"));
  const same = again.origin === assembly.origin && again.bytes.join(" ") === assembly.bytes.join(" ");
  const machine = new Machine(isa);
  machine.load(assembly.origin, assembly.bytes);
  machine.run(assembly.symbols.get("start") ?? assembly.origin, 2000);
  const size = `${assembly.bytes.length} bytes at $${hex(assembly.origin, 4)}, ${assembly.symbols.size} symbols`;
  console.log(`${name}: ${size}; ${disassembly.length} disassembled lines reassemble to the same bytes: ${same}`);
  console.log(`  ${machine}  ${cell}=${machine.read(assembly.symbols.get(cell) ?? 0)}`);
  if (name === "subroutine") console.log(`  disassembly: ${disassembly.slice(0, 9).join("; ")}`);
}

const BROKEN = `        .org $10
begin:  LDA #300
        JMP nowhere
begin:  NOP
        FROB #1
        STA #5
        .byte 1, 256
        LDA table,Y
        .equ LIMIT 10 / 0
        ADD $12G4
        .ascii "text"
        .byte "text
table:  .word begin, $10000`;

console.log("-- errors");
const broken = assembler.assemble(BROKEN);
for (const error of broken.errors) {
  console.log(`line ${String(error.line).padStart(2)}: ${error.message}`);
}
console.log(`${broken.errors.length} errors in ${BROKEN.split("\n").length} lines; begin=$${hex(broken.symbols.get("begin") ?? 0, 4)}`);

console.log("-- run-time faults");
const faulty: readonly (readonly [string, string])[] = [
  ["jump out of memory", "start: LDA #1\n JMP $8000"],
  ["return without a call", "start: RET"],
  ["endless loop", "start: INX\n JMP start"],
  ["data executed", "start: NOP\n .byte $FF"],
];
for (const [title, source] of faulty) {
  const assembly = assembled(title, source);
  const machine = new Machine(isa);
  machine.load(assembly.origin, assembly.bytes);
  try {
    machine.run(assembly.origin, 300);
    console.log(`${title}: halted`);
  } catch (error) {
    if (!(error instanceof MachineFault)) throw error;
    console.log(`${title}: ${error.message} (pc=$${hex(error.pc, 4)} after ${error.cycles} cycles)`);
  }
}
