import type { Database } from "./database.ts";

export interface Migration {
  readonly version: number;
  readonly name: string;
  // What the migration does, in words. Its checksum is taken from this text.
  readonly description: string;
  // Versions that must come before this one.
  readonly requires?: readonly number[];
  up(db: Database): Promise<void>;
  // Absent for a migration that cannot be undone.
  down?(db: Database): Promise<void>;
}

// FNV-1a over the migration's identity and description, as eight hexadecimal digits.
export function checksum(migration: Migration): string {
  let hash = 0x811c9dc5;
  for (const ch of `${migration.version}:${migration.name}:${migration.description}`) {
    hash = Math.imul(hash ^ (ch.codePointAt(0) ?? 0), 0x01000193) >>> 0;
  }
  return hash.toString(16).padStart(8, "0");
}

export class MigrationError extends Error {
  readonly version: number;
  constructor(version: number, message: string) {
    super(message);
    this.name = "MigrationError";
    this.version = version;
  }
}

export class VersionGap extends MigrationError {
  readonly missing: number;
  constructor(missing: number, found: number) {
    super(found, `version ${missing} is missing: ${found} follows ${missing - 1}`);
    this.name = "VersionGap";
    this.missing = missing;
  }
}

export class DependencyError extends MigrationError {
  readonly requires: number;
  constructor(version: number, requires: number) {
    super(version, `migration ${version} requires ${requires}, which does not come before it`);
    this.name = "DependencyError";
    this.requires = requires;
  }
}

export class ChecksumMismatch extends MigrationError {
  readonly recorded: string;
  readonly actual: string;
  constructor(version: number, recorded: string, actual: string) {
    super(version, `migration ${version} was applied as ${recorded} but the catalog has ${actual}`);
    this.name = "ChecksumMismatch";
    this.recorded = recorded;
    this.actual = actual;
  }
}

export class MissingDown extends MigrationError {
  constructor(migration: Migration) {
    super(migration.version, `migration ${migration.version} ${migration.name} has no down`);
    this.name = "MissingDown";
  }
}

export class RunnerLocked extends Error {
  readonly holder: string;
  constructor(holder: string) {
    super(`the runner is locked by ${holder}`);
    this.name = "RunnerLocked";
    this.holder = holder;
  }
}

// A migration's `up` threw. Its own changes were put back; `undone` lists the migrations of the
// same run that were then rolled back, newest first.
export class MigrationFailed extends MigrationError {
  readonly reason: { readonly name: string; readonly message: string };
  readonly undone: readonly number[];
  readonly log: readonly string[];
  constructor(migration: Migration, reason: { readonly name: string; readonly message: string }, undone: readonly number[], log: readonly string[]) {
    super(migration.version, `migration ${migration.version} ${migration.name} failed: ${reason.message}`);
    this.name = "MigrationFailed";
    this.reason = reason;
    this.undone = undone;
    this.log = log;
  }
}

// A catalog in version order, checked: the versions run 1, 2, 3 and so on without a gap, and
// every requirement names an earlier version.
export function ordered(migrations: readonly Migration[]): Migration[] {
  const sorted = [...migrations].sort((a, b) => a.version - b.version);
  sorted.forEach((migration, index) => {
    if (migration.version < index + 1) {
      throw new MigrationError(migration.version, `version ${migration.version} is declared twice`);
    }
    if (migration.version > index + 1) throw new VersionGap(index + 1, migration.version);
    for (const required of migration.requires ?? []) {
      if (required < 1 || required >= migration.version) throw new DependencyError(migration.version, required);
    }
  });
  return sorted;
}
