import { Vec2, round } from "./vector.ts";

export interface Shape {
  readonly name: string;
  area(): number;
  perimeter(): number;
  centroid(): Vec2;
}

export class Circle implements Shape {
  readonly name = "circle";

  constructor(
    readonly center: Vec2,
    readonly radius: number,
  ) {}

  area(): number {
    return Math.PI * this.radius * this.radius;
  }

  perimeter(): number {
    return 2 * Math.PI * this.radius;
  }

  centroid(): Vec2 {
    return this.center;
  }
}

export class Polygon implements Shape {
  constructor(
    readonly name: string,
    readonly points: Vec2[],
  ) {
    if (points.length < 3) {
      throw new Error(`a polygon needs three points, ${name} has ${points.length}`);
    }
  }

  static regular(sides: number, radius: number): Polygon {
    const points: Vec2[] = [];
    for (let i = 0; i < sides; i++) {
      points.push(Vec2.fromPolar(radius, (2 * Math.PI * i) / sides));
    }
    return new Polygon(`regular ${sides}-gon`, points);
  }

  private signedArea(): number {
    let sum = 0;
    for (let i = 0; i < this.points.length; i++) {
      const a = this.points[i];
      const b = this.points[(i + 1) % this.points.length];
      sum += a.cross(b);
    }
    return sum / 2;
  }

  area(): number {
    return Math.abs(this.signedArea());
  }

  perimeter(): number {
    let total = 0;
    for (let i = 0; i < this.points.length; i++) {
      total += this.points[i].distanceTo(this.points[(i + 1) % this.points.length]);
    }
    return total;
  }

  centroid(): Vec2 {
    const area = this.signedArea();
    let cx = 0;
    let cy = 0;
    for (let i = 0; i < this.points.length; i++) {
      const a = this.points[i];
      const b = this.points[(i + 1) % this.points.length];
      const f = a.cross(b);
      cx += (a.x + b.x) * f;
      cy += (a.y + b.y) * f;
    }
    return new Vec2(cx / (6 * area), cy / (6 * area));
  }

  isConvex(): boolean {
    let sign = 0;
    const n = this.points.length;
    for (let i = 0; i < n; i++) {
      const a = this.points[i];
      const b = this.points[(i + 1) % n];
      const c = this.points[(i + 2) % n];
      const turn = b.subtract(a).cross(c.subtract(b));
      if (turn !== 0) {
        const current = turn > 0 ? 1 : -1;
        if (sign !== 0 && current !== sign) {
          return false;
        }
        sign = current;
      }
    }
    return true;
  }
}

export function triangleAngles(a: Vec2, b: Vec2, c: Vec2): number[] {
  const sides = [b.distanceTo(c), a.distanceTo(c), a.distanceTo(b)];
  return sides.map((opposite, i) => {
    const others = sides.filter((_, j) => j !== i);
    const cosine = (others[0] * others[0] + others[1] * others[1] - opposite * opposite) / (2 * others[0] * others[1]);
    return round((Math.acos(cosine) * 180) / Math.PI, 2);
  });
}

export function convexHull(points: Vec2[]): Vec2[] {
  const sorted = points.slice().sort((p, q) => (p.x !== q.x ? p.x - q.x : p.y - q.y));
  const build = (input: Vec2[]): Vec2[] => {
    const hull: Vec2[] = [];
    for (const p of input) {
      while (hull.length >= 2 && hull[hull.length - 1].subtract(hull[hull.length - 2]).cross(p.subtract(hull[hull.length - 1])) <= 0) {
        hull.pop();
      }
      hull.push(p);
    }
    hull.pop();
    return hull;
  };
  return [...build(sorted), ...build(sorted.slice().reverse())];
}
