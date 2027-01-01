export class VcsError extends Error {
  constructor(message: string) {
    super(message);
    this.name = "VcsError";
  }
}

export class UnknownRefError extends VcsError {
  readonly ref: string;
  readonly reason: string;

  constructor(ref: string, reason: string) {
    super(`unknown ref "${ref}": ${reason}`);
    this.name = "UnknownRefError";
    this.ref = ref;
    this.reason = reason;
  }
}

export type ConflictReason = "both-modified" | "both-added" | "modify-delete" | "delete-modify";

export interface Conflict {
  readonly path: string;
  readonly reason: ConflictReason;
}

export class MergeConflictError extends VcsError {
  readonly ours: string;
  readonly theirs: string;
  readonly conflicts: ReadonlyArray<Conflict>;

  constructor(ours: string, theirs: string, conflicts: ReadonlyArray<Conflict>) {
    super(`merge stopped with ${conflicts.length} conflicting path(s)`);
    this.name = "MergeConflictError";
    this.ours = ours;
    this.theirs = theirs;
    this.conflicts = conflicts;
  }
}
