import { List } from "./list.ts";

const TAU = 6.283185307179586;

export interface Tone {
  readonly frequency: number;
  readonly amplitude: number;
  // Phase in turns, 0 to 1.
  readonly phase: number;
}

export class Signal {
  readonly sampleRate: number;
  private readonly samples = new List<number>();

  constructor(sampleRate: number) {
    this.sampleRate = sampleRate;
  }

  static fromTones(sampleRate: number, length: number, tones: readonly Tone[]): Signal {
    const signal = new Signal(sampleRate);
    for (let n = 0; n < length; n++) {
      let value = 0;
      for (const tone of tones) {
        value += tone.amplitude * Math.sin(TAU * ((tone.frequency * n) / sampleRate + tone.phase));
      }
      signal.push(value);
    }
    return signal;
  }

  push(value: number): void {
    this.samples.add(value);
  }

  get length(): number {
    return this.samples.length();
  }

  at(index: number): number {
    return this.samples.get(index);
  }

  map(transform: (value: number, index: number) => number): Signal {
    const out = new Signal(this.sampleRate);
    for (let i = 0; i < this.length; i++) {
      out.push(transform(this.at(i), i));
    }
    return out;
  }

  plus(other: Signal): Signal {
    if (other.length !== this.length) {
      throw new RangeError("signals of " + String(this.length) + " and " + String(other.length) + " samples");
    }
    return this.map((value, index) => value + other.at(index));
  }

  rms(): number {
    let squares = 0;
    for (let i = 0; i < this.length; i++) {
      squares += this.at(i) * this.at(i);
    }
    return Math.sqrt(squares / this.length);
  }

  peak(): number {
    let peak = 0;
    for (let i = 0; i < this.length; i++) {
      const magnitude = this.at(i) < 0 ? -this.at(i) : this.at(i);
      peak = magnitude > peak ? magnitude : peak;
    }
    return peak;
  }

  zeroCrossings(): number {
    let crossings = 0;
    for (let i = 1; i < this.length; i++) {
      if (this.at(i - 1) < 0 !== this.at(i) < 0) {
        crossings++;
      }
    }
    return crossings;
  }

  // A moving average over `width` samples: a crude low-pass filter.
  smooth(width: number): Signal {
    const out = new Signal(this.sampleRate);
    let window = 0;
    for (let i = 0; i < this.length; i++) {
      window += this.at(i);
      if (i >= width) {
        window -= this.at(i - width);
      }
      out.push(window / (i + 1 < width ? i + 1 : width));
    }
    return out;
  }
}

// A deterministic noise source: a 16-bit linear feedback shift register.
export function noise(sampleRate: number, length: number, amplitude: number, seed: number): Signal {
  const signal = new Signal(sampleRate);
  let state = seed & 0xffff;
  for (let n = 0; n < length; n++) {
    const bit = (state ^ (state >> 2) ^ (state >> 3) ^ (state >> 5)) & 1;
    state = (state >> 1) | (bit << 15);
    signal.push(((state / 65535) * 2 - 1) * amplitude);
  }
  return signal;
}

export function decibels(ratio: number): number {
  return 20 * Math.log10(ratio);
}
