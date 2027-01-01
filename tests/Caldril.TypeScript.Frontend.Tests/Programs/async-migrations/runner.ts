import type { Database } from "./database.ts";
import { ChecksumMismatch, MigrationError, MigrationFailed, MissingDown, RunnerLocked } from "./migration.ts";
import { checksum, ordered } from "./migration.ts";
import type { Migration } from "./migration.ts";

export const HISTORY = "schema_history";

export interface Step {
  readonly direction: "up" | "down";
  readonly migration: Migration;
}

export class Runner {
  private readonly db: Database;
  private readonly catalog: readonly Migration[];
  private holder: string | undefined = undefined;

  constructor(db: Database, migrations: readonly Migration[]) {
    this.db = db;
    this.catalog = ordered(migrations);
  }

  get lockedBy(): string | undefined {
    return this.holder;
  }

  lock(holder: string): void {
    if (this.holder !== undefined) throw new RunnerLocked(this.holder);
    this.holder = holder;
  }

  unlock(): void {
    this.holder = undefined;
  }

  // The applied versions, oldest first, each verified: the checksum recorded when it was applied
  // must be the checksum of the catalog's migration now.
  applied(): number[] {
    const history = this.db.find(HISTORY);
    const versions: number[] = [];
    for (const row of history === undefined ? [] : history.rows()) {
      const version = row.get("version");
      const recorded = row.get("checksum");
      if (typeof version !== "number" || typeof recorded !== "string") throw new MigrationError(0, "damaged history");
      const known = this.catalog.find((candidate) => candidate.version === version);
      if (known === undefined) throw new MigrationError(version, `applied version ${version} is not in the catalog`);
      const actual = checksum(known);
      if (actual !== recorded) throw new ChecksumMismatch(version, recorded, actual);
      versions.push(version);
    }
    return versions;
  }

  current(): number {
    return this.applied().reduce((highest, version) => Math.max(highest, version), 0);
  }

  // The steps that would take the database to `target`. Nothing runs: this is the dry run.
  plan(target: number): Step[] {
    const current = this.current();
    if (!Number.isInteger(target) || target < 0 || target > this.catalog.length) {
      throw new MigrationError(target, `no version ${target}: the catalog ends at ${this.catalog.length}`);
    }
    const steps: Step[] = [];
    for (let version = current + 1; version <= target; version++) {
      steps.push({ direction: "up", migration: this.catalog[version - 1] });
    }
    for (let version = current; version > target; version--) {
      const migration = this.catalog[version - 1];
      // Refused before anything is undone.
      if (migration.down === undefined) throw new MissingDown(migration);
      steps.push({ direction: "down", migration });
    }
    return steps;
  }

  // Takes the database to `target`, up or down, and gives the log of its steps. Each `up` runs in
  // a transaction; if one fails, the migrations this run had completed are undone in reverse and
  // MigrationFailed is thrown.
  async migrate(target: number, holder?: string): Promise<string[]> {
    this.lock(holder ?? "migrate");
    const log: string[] = [];
    try {
      if (this.db.find(HISTORY) === undefined) {
        await this.db.createTable(HISTORY, [
          { name: "version", type: "integer", fallback: 0 },
          { name: "name", type: "text", fallback: "" },
          { name: "checksum", type: "text", fallback: "" },
        ]);
      }
      const completed: Migration[] = [];
      for (const step of this.plan(target)) {
        const migration = step.migration;
        const label = `${step.direction} ${migration.version} ${migration.name}`;
        if (step.direction === "down") {
          await this.revert(migration);
        } else {
          this.db.begin();
          try {
            await migration.up(this.db);
            await this.db.insert(HISTORY, [migration.version, migration.name, checksum(migration)]);
            this.db.end(true);
          } catch (error) {
            if (!(error instanceof Error)) throw error;
            this.db.end(false);
            log.push(`${label}: failed, its changes are put back`);
            const undone = await this.unwind(completed, log);
            throw new MigrationFailed(migration, error, undone, log);
          }
          completed.push(migration);
        }
        log.push(label);
      }
      return log;
    } finally {
      this.unlock();
    }
  }

  private async revert(migration: Migration): Promise<void> {
    if (migration.down === undefined) throw new MissingDown(migration);
    await migration.down(this.db);
    await this.db.remove(HISTORY, (row) => row.get("version") === migration.version);
  }

  // Undoes completed migrations, newest first, stopping at one that cannot be undone.
  private async unwind(completed: readonly Migration[], log: string[]): Promise<number[]> {
    const undone: number[] = [];
    for (const migration of [...completed].reverse()) {
      if (migration.down === undefined) {
        log.push(`down ${migration.version} ${migration.name}: has no down, stopping here`);
        break;
      }
      await this.revert(migration);
      undone.push(migration.version);
      log.push(`down ${migration.version} ${migration.name}`);
    }
    return undone;
  }
}
