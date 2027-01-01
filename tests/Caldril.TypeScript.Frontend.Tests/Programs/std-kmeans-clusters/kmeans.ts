import { List } from "./list.ts";
import { ClusterError, compareVectors, distance, range, TooManyClustersError } from "./points.ts";
import type { PointSet, Vector } from "./points.ts";

export interface ClusterSummary {
  readonly centroid: Vector;
  readonly size: number;
  // The root mean square distance of the members from the centroid.
  readonly spread: number;
  // The distance from the centroid to the farthest member, and which member that is
  // (no member when the cluster is empty).
  readonly radius: number;
  readonly farthest: number | undefined;
}

export interface Assignment {
  readonly cluster: number;
  readonly distance: number;
  // Whether the point lies within the cluster's radius.
  readonly inside: boolean;
}

// The index of the nearest centroid and the distance to it; the first one wins a tie.
function nearest(point: Vector, centroids: readonly Vector[]): [number, number] {
  let best = 0;
  let least = distance(point, centroids[0]);
  for (let c = 1; c < centroids.length; c++) {
    const gap = distance(point, centroids[c]);
    if (gap < least) {
      best = c;
      least = gap;
    }
  }
  return [best, least];
}

// A partition of a point set around centroids. Clusters are numbered in the order of
// their centroids' coordinates, so the numbering does not depend on how they were found.
export class Clustering {
  readonly points: PointSet;
  readonly centroids: readonly Vector[];
  readonly rounds: number;
  readonly converged: boolean;
  private readonly labels = new List<number>();

  constructor(points: PointSet, centroids: readonly Vector[], labels: readonly number[], rounds: number, converged: boolean) {
    const order = range(centroids.length).sort((a, b) => compareVectors(centroids[a], centroids[b]));
    const rank = new Map<number, number>();
    order.forEach((old, position) => rank.set(old, position));
    this.points = points;
    this.centroids = order.map((old) => centroids[old]);
    this.rounds = rounds;
    this.converged = converged;
    for (const label of labels) {
      this.labels.add(rank.get(label) ?? 0);
    }
  }

  get k(): number {
    return this.centroids.length;
  }

  label(index: number): number {
    return this.labels.get(index);
  }

  members(cluster: number): number[] {
    return range(this.points.size).filter((index) => this.label(index) === cluster);
  }

  // The sum of squared distances from every point to its cluster's centroid.
  get inertia(): number {
    let sum = 0;
    for (let index = 0; index < this.points.size; index++) {
      const gap = distance(this.points.point(index), this.centroids[this.label(index)]);
      sum += gap * gap;
    }
    return sum;
  }

  summary(cluster: number): ClusterSummary {
    const members = this.members(cluster);
    const centroid = this.centroids[cluster];
    let squares = 0;
    let radius = 0;
    let farthest: number | undefined = undefined;
    for (const member of members) {
      const gap = distance(this.points.point(member), centroid);
      squares += gap * gap;
      if (farthest === undefined || gap > radius) {
        radius = gap;
        farthest = member;
      }
    }
    const spread = members.length === 0 ? 0 : Math.sqrt(squares / members.length);
    return { centroid, size: members.length, spread, radius, farthest };
  }

  // Where a point that was not clustered would go.
  assign(point: Vector): Assignment {
    this.points.check(point, "the new point");
    const [cluster, gap] = nearest(point, this.centroids);
    return { cluster, distance: gap, inside: gap <= this.summary(cluster).radius };
  }
}

// Seeds that do not depend on chance: the point nearest the middle of the set, then
// again and again the point farthest from every seed chosen so far.
export function farthestPointSeeds(points: PointSet, k: number): number[] {
  const all = range(points.size);
  const middle = points.centroid(all);
  let first = 0;
  for (const index of all) {
    if (distance(points.point(index), middle) < distance(points.point(first), middle)) {
      first = index;
    }
  }
  const seeds = [first];
  const reach = all.map((index) => points.between(index, first));
  while (seeds.length < k) {
    let pick = 0;
    for (const index of all) {
      if (reach[index] > reach[pick]) {
        pick = index;
      }
    }
    seeds.push(pick);
    for (const index of all) {
      reach[index] = Math.min(reach[index], points.between(index, pick));
    }
  }
  return seeds;
}

// Lloyd's iteration from the farthest-point seeds: assign every point to its nearest
// centroid, move each centroid to the mean of its points, until no point changes cluster.
export function kMeans(points: PointSet, k: number, maxRounds: number = 50): Clustering {
  if (!Number.isInteger(k) || k < 1) {
    throw new ClusterError(`the number of clusters must be a whole number of at least 1, got ${k}`);
  }
  if (k > points.size) {
    throw new TooManyClustersError(k, points.size);
  }
  let centroids = farthestPointSeeds(points, k).map((seed): Vector => points.point(seed));
  let labels: number[] = [];
  let rounds = 0;
  let changed = true;
  while (changed && rounds < maxRounds) {
    rounds++;
    const next = range(points.size).map((index) => nearest(points.point(index), centroids)[0]);
    changed = labels.length === 0 || next.some((label, index) => label !== labels[index]);
    labels = next;
    // A cluster that lost all its points keeps its centroid.
    centroids = centroids.map((old, cluster): Vector => {
      const members = range(points.size).filter((index) => labels[index] === cluster);
      return members.length === 0 ? old : points.centroid(members);
    });
  }
  return new Clustering(points, centroids, labels, rounds, !changed);
}
