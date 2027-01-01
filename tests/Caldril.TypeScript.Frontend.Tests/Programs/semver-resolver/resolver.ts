import { Range } from "./range.ts";
import type { PackageVersion, Registry } from "./registry.ts";

export interface Requirement {
  readonly name: string;
  readonly range: Range;
  /** The package that declares the requirement; absent for the root's own requirements. */
  readonly from: PackageVersion | undefined;
  /** The requirement that brought `from` into the resolution. */
  readonly parent: Requirement | undefined;
}

/** A chosen version and the requirements it satisfies, in the order they were met. */
export interface Placement {
  readonly chosen: PackageVersion;
  readonly requirements: Requirement[];
}

export type Conflict =
  | { readonly kind: "unavailable"; readonly requirement: Requirement; readonly published: readonly PackageVersion[] }
  | {
      readonly kind: "incompatible";
      readonly requirement: Requirement;
      readonly placement: { readonly chosen: PackageVersion; readonly requirements: readonly Requirement[] };
      /** Whether some published version satisfies the earlier requirements and this one together. */
      readonly reconcilable: boolean;
    };

export interface Resolution {
  readonly placements: ReadonlyMap<string, Placement>;
  readonly tried: number;
  readonly backtracks: number;
}

export class ResolutionError extends Error {
  readonly conflict: Conflict;

  constructor(conflict: Conflict, tried: number) {
    super(`${conflict.kind} requirement on ${conflict.requirement.name} after ${tried} versions tried`);
    this.name = "ResolutionError";
    this.conflict = conflict;
  }
}

/** The requirements that led to this one, from the root: `root needs a ^1.0.0; a@1.2.0 needs b ^2.0.0`. */
export function chain(requirement: Requirement): string {
  const owner = requirement.from === undefined ? "root" : requirement.from.id;
  const step = `${owner} needs ${requirement.name} ${requirement.range.source}`;
  return requirement.parent === undefined ? step : `${chain(requirement.parent)}; ${step}`;
}

class Search {
  private readonly registry: Registry;
  readonly placements = new Map<string, Placement>();
  tried = 0;
  backtracks = 0;
  /** The conflict met with the most packages already placed: the closest the search came. */
  deepest: Conflict | undefined = undefined;
  private deepestSize = -1;

  constructor(registry: Registry) {
    this.registry = registry;
  }

  private note(conflict: Conflict): void {
    if (this.placements.size > this.deepestSize) {
      this.deepest = conflict;
      this.deepestSize = this.placements.size;
    }
  }

  /** Satisfies queue[at], then the rest; a newly chosen package appends its own requirements. */
  solve(queue: readonly Requirement[], at: number): boolean {
    if (at === queue.length) {
      return true;
    }
    const requirement = queue[at];
    const versions = this.registry.versions(requirement.name);
    const placement = this.placements.get(requirement.name);
    if (placement !== undefined) {
      if (!requirement.range.test(placement.chosen.version)) {
        const all = [...placement.requirements, requirement];
        const reconcilable = versions.some((candidate) => all.every((r) => r.range.test(candidate.version)));
        const snapshot = { chosen: placement.chosen, requirements: [...placement.requirements] };
        this.note({ kind: "incompatible", requirement, placement: snapshot, reconcilable });
        return false;
      }
      placement.requirements.push(requirement);
      if (this.solve(queue, at + 1)) {
        return true;
      }
      placement.requirements.pop();
      return false;
    }
    const candidates = versions.filter((candidate) => requirement.range.test(candidate.version));
    if (candidates.length === 0) {
      this.note({ kind: "unavailable", requirement, published: versions });
      return false;
    }
    for (const chosen of candidates) {
      this.tried++;
      this.placements.set(requirement.name, { chosen, requirements: [requirement] });
      const needs: Requirement[] = chosen.dependencies.map((d) => ({ name: d.name, range: d.range, from: chosen, parent: requirement }));
      if (this.solve([...queue, ...needs], at + 1)) {
        return true;
      }
      this.placements.delete(requirement.name);
      this.backtracks++;
    }
    return false;
  }
}

/** Places every package the roots reach, highest versions first, going back to the latest choice on a conflict. */
export function resolve(registry: Registry, roots: readonly (readonly [string, string])[]): Resolution {
  const queue: Requirement[] = roots.map(([name, range]) => ({ name, range: Range.parse(range), from: undefined, parent: undefined }));
  const search = new Search(registry);
  if (!search.solve(queue, 0)) {
    if (search.deepest === undefined) {
      throw new Error("the search failed without recording a conflict");
    }
    throw new ResolutionError(search.deepest, search.tried);
  }
  return { placements: search.placements, tried: search.tried, backtracks: search.backtracks };
}
