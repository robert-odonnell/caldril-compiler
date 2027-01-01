import { Vec2, round, degrees } from "./vector.ts";
import { Polygon, convexHull, triangleAngles } from "./polygon.ts";

type Sounding = { label: string; point: Vec2; depth: number };

function survey(name: string, readings: Sounding[], minimum: number): void {
  const safe = readings.filter((r) => r.depth >= minimum);
  console.log(`${name}: ${safe.length} soundings at least ${minimum} m`);
  const points = convexHull(safe.map((r) => r.point));
  if (points.length < 3) {
    console.log("insufficient survey area");
    return;
  }
  const channel = new Polygon(name, points);
  console.log(
    `area ${round(channel.area())}, boundary ${round(channel.perimeter())}, centre ${channel.centroid()}`,
  );
  for (const [i, a] of points.entries()) {
    const b = points[(i + 1) % points.length];
    const leg = b.subtract(a);
    const bearing = (degrees(leg.angle()) + 360) % 360;
    const start = safe.find((r) => r.point === a)!;
    const end = safe.find((r) => r.point === b)!;
    console.log(
      `${start.label}-${end.label} ${round(leg.length())} m at ${round(bearing, 1)} degrees`,
    );
  }
  const first = points[0];
  let triangleArea = 0;
  for (let i = 1; i + 1 < points.length; i++) {
    const a = points[i],
      b = points[i + 1];
    const angles = triangleAngles(first, a, b);
    const patch = new Polygon("patch", [first, a, b]);
    triangleArea += patch.area();
    console.log(
      `triangle ${i}: ${angles.join("/")} area ${round(patch.area())}`,
    );
  }
  if (Math.abs(triangleArea - channel.area()) > 0.001)
    throw new Error("survey area mismatch");
}

const soundings: Sounding[] = [
  { label: "bell", point: new Vec2(-2, 1), depth: 4 },
  { label: "quay", point: new Vec2(1, -2), depth: 8 },
  { label: "gate", point: new Vec2(7, 0), depth: 6 },
  { label: "spit", point: new Vec2(8, 4), depth: 3 },
  { label: "reef", point: new Vec2(4, 7), depth: 4 },
  { label: "west", point: new Vec2(-1, 5), depth: 7 },
  { label: "mid", point: new Vec2(3, 2), depth: 9 },
  { label: "beacon", point: new Vec2(4, 4), depth: 8 },
];

for (const minimum of [3, 5, 8, 9]) survey("inner harbour", soundings, minimum);

function nearestTrack(a: Vec2, b: Vec2, readings: Sounding[]): void {
  const ab = b.subtract(a);
  const squared = ab.dot(ab);
  if (squared === 0) throw new Error("track requires two marks");
  const ordered = readings
    .map((reading) => {
      const relative = reading.point.subtract(a);
      const along = Math.min(1, Math.max(0, relative.dot(ab) / squared));
      const foot = a.add(ab.scale(along));
      return {
        label: reading.label,
        clearance: reading.depth,
        along,
        distance: reading.point.distanceTo(foot),
      };
    })
    .sort((p, q) => p.along - q.along);
  for (const mark of ordered) {
    if (mark.distance <= 2)
      console.log(
        `${mark.label}: at ${round(100 * mark.along, 1)}%, offset ${round(mark.distance)}, depth ${mark.clearance}`,
      );
  }
}

nearestTrack(new Vec2(-1, 1), new Vec2(8, 4), soundings);
