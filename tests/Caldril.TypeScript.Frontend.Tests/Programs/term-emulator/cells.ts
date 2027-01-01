export type Colour = "default" | "black" | "red" | "green" | "yellow" | "blue" | "magenta" | "cyan" | "white";

export interface Attributes {
  readonly bold: boolean;
  readonly underline: boolean;
  readonly inverse: boolean;
  readonly fg: Colour;
  readonly bg: Colour;
}

export interface Cell {
  readonly ch: string;
  readonly attrs: Attributes;
}

export const DEFAULT_ATTRS: Attributes = {
  bold: false,
  underline: false,
  inverse: false,
  fg: "default",
  bg: "default",
};

// The colours of SGR 30 to 37 and 40 to 47, in order.
export const PALETTE: ReadonlyArray<Colour> = ["black", "red", "green", "yellow", "blue", "magenta", "cyan", "white"];

export function blankCell(): Cell {
  return { ch: " ", attrs: DEFAULT_ATTRS };
}

// One mark per cell for the attribute line under a row: the first letter of the foreground
// colour (k for black, a capital when bold), else # bold underline, * bold, _ underline,
// ! inverse, ~ background colour only, and a dot for the default.
export function attrMark(attrs: Attributes): string {
  if (attrs.fg !== "default") {
    const letter = attrs.fg === "black" ? "k" : attrs.fg.slice(0, 1);
    return attrs.bold ? letter.toUpperCase() : letter;
  }
  if (attrs.bold) {
    return attrs.underline ? "#" : "*";
  }
  if (attrs.underline) {
    return "_";
  }
  if (attrs.inverse) {
    return "!";
  }
  return attrs.bg === "default" ? "." : "~";
}
