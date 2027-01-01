import type { Signal } from "./signal.ts";

const TAU = 6.283185307179586;

export interface Bin {
  readonly frequency: number;
  readonly magnitude: number;
  readonly phase: number;
}

export type Window = "rectangular" | "hann";

function windowValue(window: Window, n: number, length: number): number {
  return window === "hann" ? 0.5 - 0.5 * Math.cos((TAU * n) / length) : 1;
}

// A direct discrete Fourier transform of the first half of the spectrum, scaled so
// that a sine of amplitude A on a bin's frequency has magnitude A.
export function spectrum(signal: Signal, window: Window): Bin[] {
  const length = signal.length;
  const gain = window === "hann" ? 2 : 1;
  const bins: Bin[] = [];
  for (let k = 0; k <= length / 2; k++) {
    let real = 0;
    let imaginary = 0;
    for (let n = 0; n < length; n++) {
      const sample = signal.at(n) * windowValue(window, n, length);
      const angle = (TAU * k * n) / length;
      real += sample * Math.cos(angle);
      imaginary -= sample * Math.sin(angle);
    }
    const scale = (k === 0 || k === length / 2 ? 1 : 2) / length;
    bins.push({
      frequency: (k * signal.sampleRate) / length,
      magnitude: Math.hypot(real, imaginary) * scale * gain,
      phase: Math.atan2(imaginary, real),
    });
  }
  return bins;
}

// The Goertzel algorithm: the magnitude at one frequency without a full transform.
export function goertzel(signal: Signal, frequency: number): number {
  const omega = (TAU * frequency) / signal.sampleRate;
  const coefficient = 2 * Math.cos(omega);
  let previous = 0;
  let beforePrevious = 0;
  for (let n = 0; n < signal.length; n++) {
    const current = signal.at(n) + coefficient * previous - beforePrevious;
    beforePrevious = previous;
    previous = current;
  }
  const power = previous * previous + beforePrevious * beforePrevious - coefficient * previous * beforePrevious;
  return (2 * Math.sqrt(power < 0 ? 0 : power)) / signal.length;
}

// Local maxima above `threshold`, strongest first.
export function peaks(bins: readonly Bin[], threshold: number): Bin[] {
  const found: Bin[] = [];
  for (let k = 1; k < bins.length - 1; k++) {
    const bin = bins[k];
    if (bin.magnitude >= threshold && bin.magnitude > bins[k - 1].magnitude && bin.magnitude >= bins[k + 1].magnitude) {
      found.push(bin);
    }
  }
  return found.sort((a, b) => b.magnitude - a.magnitude);
}

const NOTE_NAMES = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

// The nearest equal-tempered note, with the error in cents.
export function nearestNote(frequency: number): { name: string; cents: number } {
  const semitones = 12 * Math.log2(frequency / 440);
  const nearest = Math.round(semitones);
  const index = (((nearest + 9) % 12) + 12) % 12;
  const octave = 4 + Math.floor((nearest + 9) / 12);
  return { name: NOTE_NAMES[index] + String(octave), cents: Math.round((semitones - nearest) * 100) };
}

export function sparkline(bins: readonly Bin[], columns: number): string {
  const levels = " .:-=+*#";
  let top = 0;
  for (const bin of bins) {
    top = bin.magnitude > top ? bin.magnitude : top;
  }
  const perColumn = bins.length / columns;
  let out = "";
  for (let c = 0; c < columns; c++) {
    let best = 0;
    for (let k = Math.floor(c * perColumn); k < Math.floor((c + 1) * perColumn) && k < bins.length; k++) {
      best = bins[k].magnitude > best ? bins[k].magnitude : best;
    }
    const level = top === 0 ? 0 : Math.round((best / top) * (levels.length - 1));
    out += levels[level];
  }
  return out;
}
