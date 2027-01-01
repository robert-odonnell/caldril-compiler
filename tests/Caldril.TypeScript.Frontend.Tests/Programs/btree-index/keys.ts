import type { Comparator } from "./btree.ts";

export interface KeySpace<K> {
  readonly name: string;
  readonly compare: Comparator<K>;
  readonly make: (n: number) => K;
  readonly show: (key: K) => string;
}

export interface SlotKey {
  readonly aisle: string;
  readonly shelf: number;
  readonly bin: number;
}

export interface Keyed<K> {
  readonly key: K;
}

const SYLLABLES: ReadonlyArray<string> = ["ka", "lo", "mi", "nu", "re", "sa", "ti", "vo"];
const AISLES = "ABCDEF";

export function compareNumbers(a: number, b: number): number {
  return a - b;
}

export function compareStrings(a: string, b: string): number {
  return a < b ? -1 : a > b ? 1 : 0;
}

export function compareSlots(a: SlotKey, b: SlotKey): number {
  if (a.aisle !== b.aisle) {
    return compareStrings(a.aisle, b.aisle);
  }
  if (a.shelf !== b.shelf) {
    return a.shelf - b.shelf;
  }
  return a.bin - b.bin;
}

export function showSlot(key: SlotKey): string {
  return `${key.aisle}${key.shelf}-${String(key.bin).padStart(2, "0")}`;
}

export function numberKeys(): KeySpace<number> {
  return {
    name: "number",
    compare: compareNumbers,
    make: (n) => n * 7 - 300,
    show: (key) => String(key),
  };
}

export function wordKeys(): KeySpace<string> {
  return {
    name: "word",
    compare: compareStrings,
    make: (n) => SYLLABLES[n % 8] + SYLLABLES[Math.floor(n / 8) % 8] + SYLLABLES[Math.floor(n / 64) % 8],
    show: (key) => key,
  };
}

export function slotKeys(): KeySpace<SlotKey> {
  return {
    name: "slot",
    compare: compareSlots,
    make: (n) => ({ aisle: AISLES[n % 6], shelf: Math.floor(n / 6) % 5, bin: Math.floor(n / 30) }),
    show: showSlot,
  };
}
