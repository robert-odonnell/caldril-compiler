import { decibels, noise, Signal } from "./signal.ts";
import type { Tone } from "./signal.ts";
import { goertzel, nearestNote, peaks, sparkline, spectrum } from "./spectrum.ts";

const RATE = 8000;
const LENGTH = 400;

function clean(value: number, digits: number): string {
  // Tiny negative magnitudes would print as "-0.000".
  const text = value.toFixed(digits);
  return Number(text) === 0 ? (0).toFixed(digits) : text;
}

function report(title: string, signal: Signal, threshold: number): void {
  console.log("== " + title);
  console.log(
    "rms " + clean(signal.rms(), 4) + ", peak " + clean(signal.peak(), 4) + ", crest " +
      clean(decibels(signal.peak() / signal.rms()), 2) + " dB, zero crossings " + String(signal.zeroCrossings()),
  );
  const bins = spectrum(signal, "rectangular");
  console.log("[" + sparkline(bins, 50) + "] 0.." + String(RATE / 2) + " Hz");
  for (const peak of peaks(bins, threshold).slice(0, 4)) {
    const note = nearestNote(peak.frequency);
    console.log(
      "  " + String(peak.frequency).padStart(5) + " Hz  amplitude " + clean(peak.magnitude, 3) + "  " +
        clean(decibels(peak.magnitude), 1).padStart(6) + " dB  " + note.name.padEnd(3) +
        (note.cents >= 0 ? "+" : "") + String(note.cents) + " cents",
    );
  }
}

const chord: Tone[] = [
  { frequency: 440, amplitude: 1, phase: 0 },
  { frequency: 660, amplitude: 0.5, phase: 0.25 },
  { frequency: 880, amplitude: 0.25, phase: 0.5 },
];
const pure = Signal.fromTones(RATE, LENGTH, [chord[0]]);
const triad = Signal.fromTones(RATE, LENGTH, chord);

report("a pure 440 Hz tone", pure, 0.01);
report("a fifth and an octave above it", triad, 0.01);

const hiss = noise(RATE, LENGTH, 0.2, 0xace1);
const noisy = triad.plus(hiss);
report("the chord with noise", noisy, 0.1);
console.log("signal-to-noise " + clean(decibels(triad.rms() / hiss.rms()), 2) + " dB");

console.log("== Goertzel against the transform");
const bins = spectrum(triad, "rectangular");
for (const frequency of [440, 660, 880, 1000, 1320]) {
  const bin = bins[(frequency * LENGTH) / RATE];
  console.log(
    String(frequency).padStart(5) + " Hz  goertzel " + clean(goertzel(triad, frequency), 4) + "  transform " + clean(bin.magnitude, 4),
  );
}

console.log("== a tone between two bins leaks; a Hann window contains it");
const offBin = Signal.fromTones(RATE, LENGTH, [{ frequency: 450, amplitude: 1, phase: 0 }]);
for (const window of ["rectangular", "hann"] as const) {
  const leaked = spectrum(offBin, window);
  const near = [20, 21, 22, 23, 24, 25].map((k) => clean(leaked[k].magnitude, 3)).join(" ");
  const far = leaked.filter((bin) => bin.frequency >= 1000).reduce((worst, bin) => (bin.magnitude > worst ? bin.magnitude : worst), 0);
  console.log(window.padEnd(12) + "bins 400..500 Hz: " + near + "; worst above 1 kHz " + clean(decibels(far), 1) + " dB");
}

console.log("== smoothing as a low-pass filter");
const mixed = Signal.fromTones(RATE, LENGTH, [
  { frequency: 100, amplitude: 1, phase: 0 },
  { frequency: 2000, amplitude: 1, phase: 0 },
]);
for (const width of [1, 4, 8, 16]) {
  const smoothed = mixed.smooth(width);
  console.log(
    "width " + String(width).padStart(2) + ": 100 Hz " + clean(goertzel(smoothed, 100), 3) + ", 2000 Hz " + clean(goertzel(smoothed, 2000), 3) +
      ", zero crossings " + String(smoothed.zeroCrossings()),
  );
}

console.log("== notes");
for (const frequency of [440, 261.63, 329.63, 450, 27.5, 4186]) {
  const note = nearestNote(frequency);
  console.log(String(frequency).padStart(7) + " Hz is " + note.name + (note.cents === 0 ? "" : " " + (note.cents > 0 ? "+" : "") + String(note.cents) + " cents"));
}
try {
  pure.plus(Signal.fromTones(RATE, 10, chord));
} catch (error) {
  console.log("refused: " + (error instanceof RangeError ? error.message : "?"));
}
