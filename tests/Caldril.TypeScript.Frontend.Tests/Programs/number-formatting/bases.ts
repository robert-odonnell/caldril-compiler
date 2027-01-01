const DIGITS = "0123456789abcdefghijklmnopqrstuvwxyz";

export function toBase(value: number, base: number): string {
  if (base < 2 || base > 36) {
    throw new RangeError(`base ${base} is out of range`);
  }
  if (value === 0) {
    return "0";
  }
  let rest = Math.abs(value);
  let out = "";
  while (rest > 0) {
    out = DIGITS[rest % base] + out;
    rest = Math.floor(rest / base);
  }
  return value < 0 ? "-" + out : out;
}

export function fromBase(text: string, base: number): number {
  let value = 0;
  for (const ch of text.toLowerCase()) {
    const digit = DIGITS.indexOf(ch);
    if (digit < 0 || digit >= base) {
      throw new Error(`'${ch}' is not a base-${base} digit`);
    }
    value = value * base + digit;
  }
  return value;
}

export function groupThousands(value: number, separator = ","): string {
  const parts = String(value).split(".");
  const whole = parts[0];
  const fraction = parts.length > 1 ? parts[1] : undefined;
  const negative = whole.startsWith("-");
  const digits = negative ? whole.slice(1) : whole;
  const groups: string[] = [];
  for (let end = digits.length; end > 0; end -= 3) {
    groups.unshift(digits.slice(Math.max(0, end - 3), end));
  }
  const grouped = (negative ? "-" : "") + groups.join(separator);
  return fraction === undefined ? grouped : `${grouped}.${fraction}`;
}

export function bytes(size: number): string {
  const units = ["B", "KiB", "MiB", "GiB", "TiB"];
  let value = size;
  let unit = 0;
  while (value >= 1024 && unit < units.length - 1) {
    value /= 1024;
    unit++;
  }
  return `${Math.round(value * 10) / 10} ${units[unit]}`;
}
