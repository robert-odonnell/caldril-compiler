import type { Mark, NoteValue } from "./notation.ts";
import { Fraction } from "./fraction.ts";

type Part = { name: string; transpose: number; bars: Mark[][] };

interface Attack {
  pitch: string;
  at: Fraction;
  length: Fraction;
}

const names = ["C", "Db", "D", "Eb", "E", "F", "Gb", "G", "Ab", "A", "Bb", "B"];
const pitchClass = { C: 0, D: 2, E: 4, F: 5, G: 7, A: 9, B: 11 } as const;

function isPitch(letter: string): letter is keyof typeof pitchClass {
  return letter.length === 1 && "ABCDEFG".includes(letter);
}
const noteNames: Record<NoteValue, string> = {
  1: "whole",
  2: "half",
  4: "quarter",
  8: "eighth",
  16: "sixteenth",
};
function markName(mark: Mark): string {
  const rhythm =
    (mark.dotted === true ? "dotted " : "") + noteNames[mark.value];
  return mark.pitch + " " + rhythm + (mark.tie === true ? " tied" : "");
}

function transpose(text: string, shift: number): string {
  if (text.length < 2) throw new Error("expected note and octave");
  const letter = text[0];
  if (!isPitch(letter)) throw new Error("bad pitch " + text);
  let semitone: number = pitchClass[letter];
  let at = 1;
  if (text[at] === "#") {
    semitone++;
    at++;
  } else if (text[at] === "b") {
    semitone--;
    at++;
  }
  if (at === text.length) throw new Error("missing octave");
  for (const ch of text.slice(at)) {
    if (ch < "0" || ch > "9") throw new Error("invalid octave in " + text);
  }
  const octave = Number(text.slice(at));
  if (!Number.isInteger(octave)) throw new Error("bad octave");
  const concert = octave * 12 + semitone + shift;
  const pc = ((concert % 12) + 12) % 12;
  return names[pc] + Math.floor(concert / 12);
}

function perform(part: Part, barLength: Fraction): Attack[] {
  const attacks: Attack[] = [];
  let cursor = Fraction.ZERO;
  let tie = false;
  for (const [i, notes] of part.bars.entries()) {
    let elapsed = Fraction.ZERO;
    for (const note of notes) {
      const length = new Fraction(
        note.dotted === true ? 3 : 1,
        note.value * (note.dotted === true ? 2 : 1),
      );
      const pitch =
        note.pitch === "rest" ? "rest" : transpose(note.pitch, part.transpose);
      if (tie) {
        const last = attacks.at(-1);
        if (last === undefined || last.pitch !== pitch)
          throw new Error("broken tie in bar " + (i + 1));
        last.length = last.length.add(length);
      } else if (pitch !== "rest") attacks.push({ pitch, at: cursor, length });
      tie = note.tie === true;
      cursor = cursor.add(length);
      elapsed = elapsed.add(length);
    }
    if (!elapsed.equals(barLength))
      throw new Error(`bar ${i + 1} totals ${elapsed}, expected ${barLength}`);
  }
  if (tie) throw new Error("unfinished tie");
  return attacks;
}

const melody: Mark[][] = [
  [
    { pitch: "C4", value: 4, dotted: true },
    { pitch: "D4", value: 8 },
    { pitch: "E4", value: 4, tie: true },
  ],
  [
    { pitch: "E4", value: 4 },
    { pitch: "F#4", value: 4 },
    { pitch: "rest", value: 4 },
  ],
  [
    { pitch: "Bb3", value: 2 },
    { pitch: "A3", value: 4 },
  ],
];
for (const [index, bar] of melody.entries())
  console.log(`bar ${index + 1}: ${bar.map(markName).join(", ")}`);

const parts: Part[] = [
  { name: "flute", transpose: 0, bars: melody },
  { name: "clarinet", transpose: -2, bars: melody },
  { name: "horn", transpose: -7, bars: melody },
  { name: "rehearsal cut", transpose: 0, bars: melody.slice(0, 1) },
  { name: "short bar", transpose: 0, bars: [[{ pitch: "C3", value: 2 }]] },
];

for (const part of parts) {
  console.log(part.name);
  try {
    for (const a of perform(part, new Fraction(3, 4)))
      console.log(`  ${a.at}: ${a.pitch} for ${a.length}`);
  } catch (error) {
    if (!(error instanceof Error)) throw error;
    console.log("  " + error.message);
  }
}

for (const name of ["Bb", "C#x", "G9"]) {
  try {
    console.log(name + " down a fifth: " + transpose(name, -7));
  } catch (error) {
    if (!(error instanceof Error)) throw error;
    console.log(error.message);
  }
}
