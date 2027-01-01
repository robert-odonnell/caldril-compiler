export const PI = 3.141592653589793;
export const TAU = 2 * PI;

export function radians(degrees: number): number {
  return (degrees * PI) / 180;
}

export function degrees(angle: number): number {
  return (angle * 180) / PI;
}

// The angle reduced to the range from 0 up to a full turn.
export function normalize(angle: number): number {
  const turns = Math.floor(angle / TAU);
  const reduced = angle - turns * TAU;
  return reduced < 0 ? reduced + TAU : reduced;
}

// Degrees, arc minutes and arc seconds, as astronomers print angles.
export function sexagesimal(angle: number): string {
  const totalSeconds = Math.round(degrees(normalize(angle)) * 3600);
  const wholeDegrees = Math.floor(totalSeconds / 3600);
  const minutes = Math.floor((totalSeconds - wholeDegrees * 3600) / 60);
  const seconds = totalSeconds - wholeDegrees * 3600 - minutes * 60;
  return (
    String(wholeDegrees).padStart(3) + "d" + String(minutes).padStart(2, "0") + "'" + String(seconds).padStart(2, "0") + '"'
  );
}

export interface Vector {
  readonly x: number;
  readonly y: number;
}

export function rotate(v: Vector, angle: number): Vector {
  const c = Math.cos(angle);
  const s = Math.sin(angle);
  return { x: v.x * c - v.y * s, y: v.x * s + v.y * c };
}

export function length(v: Vector): number {
  return Math.hypot(v.x, v.y);
}

export function bearing(v: Vector): number {
  return normalize(Math.atan2(v.y, v.x));
}
