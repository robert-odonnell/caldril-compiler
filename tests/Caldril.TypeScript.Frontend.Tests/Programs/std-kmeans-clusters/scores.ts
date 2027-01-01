import { kMeans } from "./kmeans.ts";
import type { Clustering } from "./kmeans.ts";
import type { PointSet } from "./points.ts";

// The mean silhouette of a clustering: for each point, how much nearer its own cluster
// is than the next nearest one, from -1 to 1. One cluster has no silhouette.
export function silhouette(clustering: Clustering): number | undefined {
  if (clustering.k < 2) {
    return undefined;
  }
  const points = clustering.points;
  const groups: number[][] = [];
  for (let cluster = 0; cluster < clustering.k; cluster++) {
    groups.push(clustering.members(cluster));
  }
  const meanGap = (index: number, group: readonly number[], others: number): number =>
    group.reduce((sum, member) => sum + points.between(index, member), 0) / others;
  let total = 0;
  for (let index = 0; index < points.size; index++) {
    const own = clustering.label(index);
    let beyond = Infinity;
    for (let cluster = 0; cluster < groups.length; cluster++) {
      if (cluster !== own && groups[cluster].length > 0) {
        beyond = Math.min(beyond, meanGap(index, groups[cluster], groups[cluster].length));
      }
    }
    // A point alone in its cluster, or with no other cluster to compare with, scores 0.
    if (groups[own].length > 1 && beyond !== Infinity) {
      const within = meanGap(index, groups[own], groups[own].length - 1);
      total += (beyond - within) / Math.max(within, beyond);
    }
  }
  return total / points.size;
}

export interface SweepRow {
  readonly k: number;
  readonly clustering: Clustering;
  readonly inertia: number;
  // How much the inertia fell from k - 1 clusters; absent for the first row.
  readonly gain: number | undefined;
  readonly silhouette: number | undefined;
}

// K-means for every k from 1 up to the limit.
export function sweep(points: PointSet, limit: number): SweepRow[] {
  const rows: SweepRow[] = [];
  let previous: number | undefined = undefined;
  for (let k = 1; k <= limit; k++) {
    const clustering = kMeans(points, k);
    const inertia = clustering.inertia;
    const gain = previous === undefined ? undefined : previous - inertia;
    rows.push({ k, clustering, inertia, gain, silhouette: silhouette(clustering) });
    previous = inertia;
  }
  return rows;
}

// The elbow of the inertia curve: the k whose gain is the largest multiple of the gain
// of the k after it. The first and last rows have no such ratio.
export function elbow(rows: readonly SweepRow[]): SweepRow | undefined {
  let best: SweepRow | undefined = undefined;
  let sharpest = 0;
  for (let i = 1; i + 1 < rows.length; i++) {
    const gain = rows[i].gain ?? 0;
    const after = Math.max(rows[i + 1].gain ?? 0, 1e-9);
    if (gain / after > sharpest) {
      sharpest = gain / after;
      best = rows[i];
    }
  }
  return best;
}

export function bestSilhouette(rows: readonly SweepRow[]): SweepRow | undefined {
  let best: SweepRow | undefined = undefined;
  for (const row of rows) {
    if (row.silhouette !== undefined && (best === undefined || row.silhouette > (best.silhouette ?? -1))) {
      best = row;
    }
  }
  return best;
}
