export const PI = 3.141592653589793;

const COMPASS = ["N", "NNE", "NE", "ENE", "E", "ESE", "SE", "SSE", "S", "SSW", "SW", "WSW", "W", "WNW", "NW", "NNW"];

// A number in fixed notation. A value that rounds to zero is written without a minus sign.
export function fixed(value: number, digits: number): string {
  const text = value.toFixed(digits);
  return Number(text) === 0 ? (0).toFixed(digits) : text;
}

// Keeps a sine or cosine that rounding pushed past 1 inside the domain of asin and acos.
export function clamp(value: number): number {
  return value > 1 ? 1 : value < -1 ? -1 : value;
}

// An angle, kept in degrees so that the inputs stay exactly as they were written.
export class Angle {
  readonly degrees: number;

  private constructor(degrees: number) {
    this.degrees = degrees;
  }

  static ofDegrees(degrees: number): Angle {
    return new Angle(degrees);
  }

  static ofRadians(radians: number): Angle {
    return new Angle((radians * 180) / PI);
  }

  // Degrees and minutes of arc, the sign given apart: Angle.ofMinutes(-1, 33, 55.5) is 33d55.5' south.
  static ofMinutes(sign: 1 | -1, degrees: number, minutes: number): Angle {
    return new Angle(sign * (degrees + minutes / 60));
  }

  get radians(): number {
    return (this.degrees * PI) / 180;
  }

  sin(): number {
    return Math.sin(this.radians);
  }

  cos(): number {
    return Math.cos(this.radians);
  }

  plus(other: Angle): Angle {
    return new Angle(this.degrees + other.degrees);
  }

  minus(other: Angle): Angle {
    return new Angle(this.degrees - other.degrees);
  }

  times(factor: number): Angle {
    return new Angle(this.degrees * factor);
  }

  // The same direction from 0 up to, not including, 360.
  asBearing(): Angle {
    return new Angle(((this.degrees % 360) + 360) % 360);
  }

  // The same meridian from -180 up to, not including, 180.
  asLongitude(): Angle {
    const inRange = this.degrees >= -180 && this.degrees < 180;
    return inRange ? this : new Angle(this.plus(new Angle(180)).asBearing().degrees - 180);
  }

  // Three digits and a tenth, as bearings are spoken: 007.5, 288.3. A bearing that rounds to 360 is 000.0.
  bearingText(): string {
    const tenths = Math.floor(this.asBearing().degrees * 10 + 0.5) % 3600;
    return (tenths / 10).toFixed(1).padStart(5, "0");
  }

  // The nearest of the sixteen compass points.
  compassPoint(): string {
    const point = Math.floor(this.asBearing().degrees / 22.5 + 0.5) % 16;
    return COMPASS[point];
  }

  // Degrees and minutes to a tenth, with a letter for the sign: 51d28.6'N. The minutes never round up to 60.
  degreesMinutes(width: number, positive: string, negative: string): string {
    const size = this.degrees < 0 ? -this.degrees : this.degrees;
    const tenths = Math.floor(size * 600 + 0.5);
    const whole = Math.floor(tenths / 600);
    const minutes = ((tenths - whole * 600) / 10).toFixed(1).padStart(4, "0");
    const letter = this.degrees < 0 && tenths > 0 ? negative : positive;
    return `${String(whole).padStart(width, "0")}d${minutes}'${letter}`;
  }
}
