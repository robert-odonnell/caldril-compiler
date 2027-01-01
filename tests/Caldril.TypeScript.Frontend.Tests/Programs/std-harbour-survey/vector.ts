export class Vec2 {
  readonly x: number;
  readonly y: number;

  constructor(x: number, y: number) {
    this.x = x;
    this.y = y;
  }

  static fromPolar(length: number, radians: number): Vec2 {
    return new Vec2(length * Math.cos(radians), length * Math.sin(radians));
  }

  add(other: Vec2): Vec2 {
    return new Vec2(this.x + other.x, this.y + other.y);
  }

  subtract(other: Vec2): Vec2 {
    return new Vec2(this.x - other.x, this.y - other.y);
  }

  scale(factor: number): Vec2 {
    return new Vec2(this.x * factor, this.y * factor);
  }

  dot(other: Vec2): number {
    return this.x * other.x + this.y * other.y;
  }

  cross(other: Vec2): number {
    return this.x * other.y - this.y * other.x;
  }

  length(): number {
    return Math.hypot(this.x, this.y);
  }

  angle(): number {
    return Math.atan2(this.y, this.x);
  }

  distanceTo(other: Vec2): number {
    return this.subtract(other).length();
  }

  toString(): string {
    return `(${round(this.x)}, ${round(this.y)})`;
  }
}

export function round(value: number, places = 3): number {
  const factor = Math.pow(10, places);
  const rounded = Math.round(value * factor) / factor;
  return rounded === 0 ? 0 : rounded;
}

export function degrees(radians: number): number {
  return (radians * 180) / Math.PI;
}
