import { List } from "./list.ts";
import type { Clustering } from "./kmeans.ts";
import { ClusterError, range } from "./points.ts";
import type { PointSet } from "./points.ts";

export const NOISE = -1;
const UNSEEN = -2;

export class DensityClustering {
  readonly clusters: number;
  private readonly labels = new List<number>();

  constructor(labels: readonly number[], clusters: number) {
    this.clusters = clusters;
    for (const label of labels) {
      this.labels.add(label);
    }
  }

  get size(): number {
    return this.labels.length();
  }

  // The cluster of a point, or NOISE.
  label(index: number): number {
    return this.labels.get(index);
  }

  get noise(): number[] {
    return range(this.size).filter((index) => this.label(index) === NOISE);
  }
}

// DBSCAN: a point with at least minPoints points within eps (itself included) is a
// core point; clusters grow from core points through their neighbours; what no core
// point reaches is noise. Points are visited in index order.
export function dbscan(points: PointSet, eps: number, minPoints: number): DensityClustering {
  if (!(eps > 0) || !Number.isInteger(minPoints) || minPoints < 1) {
    throw new ClusterError(`DBSCAN needs a positive radius and a whole neighbour count, got ${eps} and ${minPoints}`);
  }
  const all = range(points.size);
  const neighbours = (index: number): number[] => all.filter((other) => points.between(index, other) <= eps);
  const labels = all.map(() => UNSEEN);
  let clusters = 0;
  for (const index of all) {
    if (labels[index] !== UNSEEN) {
      continue;
    }
    const around = neighbours(index);
    if (around.length < minPoints) {
      labels[index] = NOISE;
      continue;
    }
    labels[index] = clusters;
    const queue = [...around];
    for (let head = 0; head < queue.length; head++) {
      const reached = queue[head];
      if (labels[reached] === NOISE) {
        labels[reached] = clusters;
      }
      if (labels[reached] !== UNSEEN) {
        continue;
      }
      labels[reached] = clusters;
      const further = neighbours(reached);
      if (further.length >= minPoints) {
        queue.push(...further);
      }
    }
    clusters++;
  }
  return new DensityClustering(labels, clusters);
}

export interface Agreement {
  // For each density cluster, the k-means cluster that shares the most points with it.
  readonly matches: readonly number[];
  // Points whose two clusters correspond, and the points that DBSCAN left as noise.
  readonly agreed: number;
  readonly noise: number;
}

export function agreement(density: DensityClustering, partition: Clustering): Agreement {
  const matches: number[] = [];
  let agreed = 0;
  for (let cluster = 0; cluster < density.clusters; cluster++) {
    const shared = range(partition.k).map(() => 0);
    for (let index = 0; index < density.size; index++) {
      if (density.label(index) === cluster) {
        shared[partition.label(index)]++;
      }
    }
    const most = Math.max(...shared);
    matches.push(shared.indexOf(most));
    agreed += most;
  }
  return { matches, agreed, noise: density.noise.length };
}
