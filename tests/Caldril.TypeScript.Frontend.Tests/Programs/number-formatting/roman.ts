const NUMERALS: { value: number; symbol: string }[] = [
  { value: 1000, symbol: "M" },
  { value: 900, symbol: "CM" },
  { value: 500, symbol: "D" },
  { value: 400, symbol: "CD" },
  { value: 100, symbol: "C" },
  { value: 90, symbol: "XC" },
  { value: 50, symbol: "L" },
  { value: 40, symbol: "XL" },
  { value: 10, symbol: "X" },
  { value: 9, symbol: "IX" },
  { value: 5, symbol: "V" },
  { value: 4, symbol: "IV" },
  { value: 1, symbol: "I" },
];

export function toRoman(n: number): string {
  if (!Number.isInteger(n) || n < 1 || n > 3999) {
    throw new RangeError(`${n} cannot be written in Roman numerals`);
  }
  let rest = n;
  let out = "";
  for (const { value, symbol } of NUMERALS) {
    while (rest >= value) {
      out += symbol;
      rest -= value;
    }
  }
  return out;
}

const VALUES = new Map<string, number>([
  ["I", 1],
  ["V", 5],
  ["X", 10],
  ["L", 50],
  ["C", 100],
  ["D", 500],
  ["M", 1000],
]);

export function fromRoman(text: string): number {
  let total = 0;
  for (let i = 0; i < text.length; i++) {
    const value = VALUES.get(text[i]);
    if (value === undefined) {
      throw new Error(`'${text[i]}' is not a Roman numeral`);
    }
    const next = i + 1 < text.length ? VALUES.get(text[i + 1]) ?? 0 : 0;
    total += value < next ? -value : value;
  }
  if (toRoman(total) !== text) {
    throw new Error(`'${text}' is not in canonical form (${toRoman(total)})`);
  }
  return total;
}
