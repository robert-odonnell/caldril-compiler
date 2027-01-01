import { Colour } from "./colour.ts";
import { Table } from "./table.ts";

interface Swatch {
  name: string;
  colour: Colour;
}

class Palette {
  private swatches: Swatch[] = [];
  add(name: string, text: string): void {
    if (this.swatches.some((s) => s.name === name))
      throw new Error("duplicate swatch " + name);
    this.swatches.push({ name, colour: Colour.parse(text) });
  }
  nearest(c: Colour): Swatch {
    if (this.swatches.length === 0) throw new Error("empty palette");
    let best = this.swatches[0];
    for (const candidate of this.swatches.slice(1))
      if (candidate.colour.distance(c) < best.colour.distance(c))
        best = candidate;
    return best;
  }
  ramp(from: string, to: string, steps: number): void {
    const a = Colour.parse(from),
      b = Colour.parse(to);
    type Row = { hex: string; stock: string; ink: string; error: number };
    const table = new Table<Row>([
      { title: "Blend", value: (r) => r.hex },
      { title: "Ink", value: (r) => r.ink },
      { title: "Nearest stock", value: (r) => r.stock },
      { title: "Distance²", align: "right", value: (r) => String(r.error) },
    ]);
    for (let i = 0; i <= steps; i++) {
      const mix = a.blend(b, i, steps);
      const closest = this.nearest(mix);
      table.add({
        hex: mix.hex(),
        stock: closest.name,
        ink: mix.ink(),
        error: closest.colour.distance(mix),
      });
    }
    console.log(table.render());
  }
}

const palette = new Palette();

for (const [name, hex] of [
  ["Chalk", "#fff"],
  ["Ink", "#112"],
  ["Ochre", "#c90"],
  ["Moss", "#356b42"],
  ["Clay", "#a50"],
  ["Sea", "#197bbd"],
  ["Mist", "#bdd"],
])
  palette.add(name, hex);

palette.ramp("#fff", "#197bbd", 5);
palette.ramp("#356b42", "#cc9900", 6);

for (const code of ["ccf", "#gg0", "#de", "#AbC"]) {
  try {
    console.log(code + " -> " + palette.nearest(Colour.parse(code)).name);
  } catch (error) {
    if (!(error instanceof Error)) throw error;
    console.log(code + ": " + error.message);
  }
}

function proofStrip(palette: Palette, hexes: string[]): void {
  const grouped = new Map<string, string[]>();
  for (const hex of hexes) {
    const closest = palette.nearest(Colour.parse(hex));
    const group = grouped.get(closest.name) ?? [];
    group.push(hex);
    grouped.set(closest.name, group);
  }
  for (const [ink, targets] of grouped) {
    console.log(
      `mix ${ink} once for ${targets.length} panels: ${targets.join(", ")}`,
    );
  }
}

proofStrip(palette, ["#ffd", "#135", "#bbb", "#1ac", "#ed0", "#ffe", "#173"]);
