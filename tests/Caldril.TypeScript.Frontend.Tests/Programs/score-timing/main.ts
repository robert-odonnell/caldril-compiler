import type { Bar, Meter, Note } from "./notation.ts";

// A whole note spans 64 ticks, including room for two dots on a sixteenth.
function duration(note: Note): number {
  const dots = note.dots ?? 0;
  if (!Number.isInteger(dots) || dots < 0 || dots > 2) {
    throw new Error(`invalid dots on ${note.pitch}`);
  }
  let part = 64 / note.value;
  let total = part;
  for (let dot = 0; dot < dots; dot++) {
    part /= 2;
    total += part;
  }
  return total;
}

function rehearse(meter: Meter, bars: Bar[], initialTempo: number): void {
  let elapsed = 0;
  let tempo = initialTempo;
  const length = meter.beats * 64 / meter.unit;
  for (let i = 0; i < bars.length; i++) {
    const bar = bars[i];
    tempo = bar.tempo ?? tempo;
    let position = 0;
    console.log(`bar ${i + 1} at ${tempo} quarter notes per minute`);
    for (const note of bar.notes) {
      const ticks = duration(note);
      console.log(`  ${position}: ${note.pitch} for ${ticks}, start ${Math.round(elapsed)} ms`);
      position += ticks;
      elapsed += ticks * 60000 / (16 * tempo);
    }
    if (position < length) {
      console.log(`  short by ${length - position} ticks`);
    } else if (position > length) {
      console.log(`  over by ${position - length} ticks`);
    } else {
      console.log("  complete");
    }
  }
  console.log(`playing time ${Math.round(elapsed)} ms`);
}

const waltz: Bar[] = [
  {
    notes: [
      { pitch: "G4", value: 4, dots: 1 },
      { pitch: "A4", value: 8 },
      { pitch: "B4", value: 4 },
    ],
  },
  {
    tempo: 120,
    notes: [{ pitch: "rest", value: 8 }, { pitch: "E4", value: 2 }],
  },
  {
    notes: [{ pitch: "D4", value: 2, dots: 2 }],
  },
];
rehearse({ beats: 3, unit: 4 }, waltz, 100);

try {
  duration({ pitch: "F4", value: 8, dots: -1 });
} catch (error) {
  if (!(error instanceof Error)) throw error;
  console.log(error.message);
}
