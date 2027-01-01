import { isOpcode, operandKind } from "./instructions.ts";
import type { Instruction, Opcode, Program } from "./instructions.ts";

export class AssemblyError extends Error {
  readonly line: number;

  constructor(line: number, message: string) {
    super("line " + String(line) + ": " + message);
    this.name = "AssemblyError";
    this.line = line;
  }
}

interface PendingInstruction {
  op: Opcode;
  operandText: string;
  line: number;
}

function stripComment(text: string): string {
  const at = text.indexOf(";");
  return (at < 0 ? text : text.slice(0, at)).trim();
}

function isLabelName(text: string): boolean {
  if (text.length === 0) {
    return false;
  }
  for (const ch of text) {
    const letter = (ch >= "a" && ch <= "z") || (ch >= "A" && ch <= "Z") || ch === "_";
    const digit = ch >= "0" && ch <= "9";
    if (!letter && !digit) {
      return false;
    }
  }
  const first = text[0];
  return !(first >= "0" && first <= "9");
}

function parseInteger(text: string, line: number): number {
  const value = Number(text);
  if (text.length === 0 || !Number.isInteger(value)) {
    throw new AssemblyError(line, "expected an integer, found '" + text + "'");
  }
  return value;
}

export function assemble(source: string): Program {
  const labels = new Map<string, number>();
  const pending: PendingInstruction[] = [];
  const lines = source.split("\n");

  for (let index = 0; index < lines.length; index++) {
    const lineNumber = index + 1;
    let text = stripComment(lines[index]);
    if (text.length === 0) {
      continue;
    }
    const colon = text.indexOf(":");
    if (colon >= 0) {
      const label = text.slice(0, colon).trim();
      if (!isLabelName(label)) {
        throw new AssemblyError(lineNumber, "bad label '" + label + "'");
      }
      if (labels.has(label)) {
        throw new AssemblyError(lineNumber, "label '" + label + "' is defined twice");
      }
      labels.set(label, pending.length);
      text = text.slice(colon + 1).trim();
      if (text.length === 0) {
        continue;
      }
    }
    const parts = text.split(" ").filter((part) => part.length > 0);
    const word = parts[0];
    if (!isOpcode(word)) {
      throw new AssemblyError(lineNumber, "unknown instruction '" + word + "'");
    }
    const kind = operandKind(word);
    if (kind === "none" && parts.length !== 1) {
      throw new AssemblyError(lineNumber, word + " takes no operand");
    }
    if (kind !== "none" && parts.length !== 2) {
      throw new AssemblyError(lineNumber, word + " takes one operand");
    }
    pending.push({ op: word, operandText: parts.length > 1 ? parts[1] : "", line: lineNumber });
  }

  const instructions: Instruction[] = [];
  for (const item of pending) {
    const kind = operandKind(item.op);
    let operand = 0;
    if (kind === "number") {
      operand = parseInteger(item.operandText, item.line);
    } else if (kind === "slot") {
      operand = parseInteger(item.operandText, item.line);
      if (operand < 0 || operand > 15) {
        throw new AssemblyError(item.line, "slot " + String(operand) + " is out of range");
      }
    } else if (kind === "label") {
      const target = labels.get(item.operandText);
      if (target === undefined) {
        throw new AssemblyError(item.line, "undefined label '" + item.operandText + "'");
      }
      operand = target;
    }
    instructions.push({ op: item.op, operand, line: item.line });
  }
  return { instructions, labels };
}
