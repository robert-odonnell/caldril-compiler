import { Ascii } from "./ascii.ts";

export class Colour {
  readonly red: number;
  readonly green: number;
  readonly blue: number;
  constructor(red: number, green: number, blue: number) {
    this.red = red;
    this.green = green;
    this.blue = blue;
  }
  static parse(text: string): Colour {
    if (!text.startsWith("#")) throw new Error("missing colour prefix");
    let digits = text.slice(1);
    if (digits.length === 3) digits = [...digits].map((ch) => ch + ch).join("");
    if (digits.length !== 6) throw new Error("expected three or six digits");
    for (const ch of digits)
      if (!Ascii.isAsciiHexDigit(ch.codePointAt(0)!))
        throw new Error("invalid hex digit " + ch);
    return new Colour(
      parseInt(digits.slice(0, 2), 16),
      parseInt(digits.slice(2, 4), 16),
      parseInt(digits.slice(4, 6), 16),
    );
  }
  hex(): string {
    const digits = "0123456789abcdef";
    return (
      "#" +
      [this.red, this.green, this.blue]
        .map((n) => digits[Math.floor(n / 16)] + digits[n % 16])
        .join("")
    );
  }
  distance(other: Colour): number {
    const r = this.red - other.red,
      g = this.green - other.green,
      b = this.blue - other.blue;
    return 2 * r * r + 4 * g * g + b * b;
  }
  blend(other: Colour, step: number, steps: number): Colour {
    const mix = (a: number, b: number) =>
      Math.round((a * (steps - step) + b * step) / steps);
    return new Colour(
      mix(this.red, other.red),
      mix(this.green, other.green),
      mix(this.blue, other.blue),
    );
  }
  ink(): string {
    const light = 299 * this.red + 587 * this.green + 114 * this.blue;
    return light >= 128000 ? "black" : "white";
  }
}
