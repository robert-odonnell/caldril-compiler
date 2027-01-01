import { agreement, dbscan } from "./density.ts";
import { kMeans } from "./kmeans.ts";
import type { Clustering } from "./kmeans.ts";
import { ClusterError, PointSet } from "./points.ts";
import type { Vector } from "./points.ts";
import { bestSilhouette, elbow, sweep } from "./scores.ts";
import type { SweepRow } from "./scores.ts";

// Four groups of eight field readings and three strays (the last three points).
const PLANE: Vector[] = [
  [1.2, 1.9], [2.1, 1.1], [2.8, 2.4], [1.7, 2.9], [2.4, 3.1], [1.1, 2.6], [2.9, 1.6], [2.0, 2.2],
  [8.3, 2.1], [9.4, 1.6], [9.9, 2.8], [8.8, 3.4], [9.2, 2.4], [10.3, 2.0], [8.6, 1.4], [9.7, 3.6],
  [2.2, 8.6], [3.1, 9.5], [3.9, 8.8], [2.7, 9.9], [3.4, 8.1], [2.0, 9.3], [3.8, 9.7], [2.9, 8.9],
  [9.1, 8.4], [10.2, 9.1], [9.6, 9.9], [8.7, 9.3], [10.0, 8.2], [9.3, 8.9], [10.6, 9.7], [8.9, 10.1],
  [5.8, 5.4], [6.1, 0.3], [12.9, 5.6],
];
// Three groups of six in space and two strays.
const SPACE: Vector[] = [
  [0.8, 1.2, 0.9], [1.4, 0.7, 1.1], [1.1, 1.5, 0.6], [0.6, 0.9, 1.4], [1.3, 1.1, 1.6], [0.9, 0.5, 0.8],
  [5.7, 1.3, 4.8], [6.4, 0.8, 5.3], [6.1, 1.6, 5.6], [5.5, 0.6, 5.1], [6.6, 1.2, 4.6], [5.9, 1.0, 5.9],
  [1.8, 6.7, 4.2], [2.5, 7.3, 3.7], [2.2, 7.6, 4.5], [1.5, 7.1, 3.9], [2.7, 6.6, 4.1], [1.9, 7.4, 3.4],
  [4.2, 3.8, 3.1], [3.3, 2.9, 5.2],
];

const show = (point: Vector): string => `(${point.map((value) => value.toFixed(2)).join(", ")})`;
const optional = (value: number | undefined, digits: number): string => (value === undefined ? "-" : value.toFixed(digits));
// Points are numbered from 1 in the output.
const numbered = (indices: readonly number[]): string => indices.map((index) => `#${index + 1}`).join(" ");

function printSweep(rows: readonly SweepRow[]): void {
  const knee = elbow(rows);
  const widest = bestSilhouette(rows);
  console.log(" k   inertia      gain  silhouette  rounds  sizes");
  for (const row of rows) {
    const sizes = row.clustering.centroids.map((_, cluster) => row.clustering.members(cluster).length).join(" ");
    const marks = `${row === knee ? "  <- elbow" : ""}${row === widest ? "  <- best silhouette" : ""}`;
    const cells = [
      String(row.k).padStart(2),
      row.inertia.toFixed(2).padStart(10),
      optional(row.gain, 2).padStart(10),
      optional(row.silhouette, 3).padStart(12),
      String(row.clustering.rounds).padStart(8),
    ];
    console.log(`${cells.join("")}  ${sizes}${marks}`);
  }
}

function printClusters(clustering: Clustering): void {
  for (let cluster = 0; cluster < clustering.k; cluster++) {
    const summary = clustering.summary(cluster);
    const edge = summary.farthest === undefined ? "no members" : `radius ${summary.radius.toFixed(3)} at #${summary.farthest + 1}`;
    const body = `size ${summary.size}, rms spread ${summary.spread.toFixed(3)}, ${edge}`;
    console.log(`cluster ${cluster + 1}: centroid ${show(summary.centroid)}, ${body}`);
  }
}

function compare(points: PointSet, clustering: Clustering, eps: number, minPoints: number): void {
  const density = dbscan(points, eps, minPoints);
  const match = agreement(density, clustering);
  const pairs = match.matches.map((cluster, index) => `${index + 1}=${cluster + 1}`).join(" ");
  console.log(`DBSCAN (eps ${eps}, ${minPoints} neighbours): ${density.clusters} clusters, noise ${numbered(density.noise)}`);
  console.log(`its clusters against k-means: ${pairs}; the two agree on ${match.agreed} of ${points.size} points`);
  const homes = density.noise.map((index) => `#${index + 1} in ${clustering.label(index) + 1}`).join(", ");
  console.log(`k-means has no noise: it puts ${homes}`);
}

function attempt(label: string, action: () => string): void {
  try {
    console.log(`${label}: ${action()}`);
  } catch (error) {
    if (!(error instanceof ClusterError)) {
      throw error;
    }
    console.log(`${label}: ${error.name}: ${error.message}`);
  }
}

console.log(`-- ${PLANE.length} points in the plane, k-means from farthest-point seeds for k = 1 to 6`);
const plane = new PointSet(PLANE);
const planeRows = sweep(plane, 6);
printSweep(planeRows);
const planeBest = elbow(planeRows)?.clustering ?? kMeans(plane, 1);
console.log(`-- the ${planeBest.k} clusters at the elbow (converged: ${planeBest.converged})`);
printClusters(planeBest);
compare(plane, planeBest, 1.6, 4);

console.log("-- new readings");
for (const reading of [[2.5, 2.0], [9.0, 6.0], [6.0, 9.2], [12.0, 9.5], [5.9, 5.5]]) {
  const placed = planeBest.assign(reading);
  const where = placed.inside ? "inside its radius" : "outside its radius";
  console.log(`${show(reading)} -> cluster ${placed.cluster + 1} at ${placed.distance.toFixed(3)}, ${where}`);
}

console.log(`-- ${SPACE.length} points in space`);
const space = new PointSet(SPACE);
const spaceRows = sweep(space, 6);
printSweep(spaceRows);
const spaceBest = elbow(spaceRows)?.clustering ?? kMeans(space, 1);
printClusters(spaceBest);
compare(space, spaceBest, 1.5, 3);

console.log("-- what is refused");
attempt("36 clusters of 35 points", () => String(kMeans(plane, 36).k));
attempt("35 clusters of 35 points", () => `inertia ${kMeans(plane, 35).inertia.toFixed(2)}`);
attempt("no clusters", () => String(kMeans(plane, 0).k));
attempt("no points", () => String(new PointSet([]).size));
attempt("a ragged table", () => String(new PointSet([[1, 2], [3, 4], [5, 6, 7]]).size));
attempt("a reading in space", () => String(planeBest.assign([1, 2, 3]).cluster));
