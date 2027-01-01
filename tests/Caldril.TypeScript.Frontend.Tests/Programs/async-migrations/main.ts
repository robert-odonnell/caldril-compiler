import { catalog, marker } from "./catalog.ts";
import { Database } from "./database.ts";
import { checksum, MigrationFailed, ordered } from "./migration.ts";
import type { Migration } from "./migration.ts";
import { HISTORY, Runner } from "./runner.ts";

const db = new Database();
const runner = new Runner(db, catalog());

function schema(): string[] {
  return db.list().filter((table) => table.name !== HISTORY).map((table) => table.describe());
}

function rowTexts(table: string): string[] {
  return (db.find(table)?.rowTexts() ?? []).map((line) => `${table}: ${line}`);
}

function printState(): void {
  const applied = runner.applied().join(" ");
  console.log(`version ${runner.current()}, applied [${applied}], lock ${runner.lockedBy ?? "free"}`);
  for (const line of schema()) {
    console.log("  " + line);
  }
}

function planText(target: number): string {
  return runner.plan(target).map((step) => `${step.direction} ${step.migration.version}`).join(", ");
}

async function migrate(target: number): Promise<string> {
  const log = await runner.migrate(target);
  return log.join("; ");
}

function accepted(migrations: readonly Migration[]): string {
  return "accepted in the order " + ordered(migrations).map((migration) => migration.version).join(" ");
}

async function attempt(label: string, action: () => Promise<string>): Promise<void> {
  try {
    console.log(`${label}: ${await action()}`);
  } catch (error) {
    if (!(error instanceof Error)) throw error;
    console.log(`${label}: ${error.name}: ${error.message}`);
  }
}

console.log("-- the catalog in version order");
for (const migration of ordered(catalog())) {
  const requires = migration.requires === undefined ? "-" : migration.requires.join(",");
  console.log(
    `${migration.version} ${migration.name.padEnd(19)} ${checksum(migration)}  requires ${requires.padEnd(4)}` +
      (migration.down === undefined ? "no down" : "down"),
  );
}

console.log("-- catalogs that are checked before anything runs");
const one = marker(1, "one", "the first");
const two = marker(2, "two", "the second");
await attempt("versions 3 1 2", async () => accepted([marker(3, "three", "the third", [1, 2]), one, two]));
await attempt("versions 1 2 4", async () => accepted([one, two, marker(4, "four", "the fourth")]));
await attempt("versions 1 2 2", async () => accepted([one, two, marker(2, "again", "the second again")]));
await attempt("1 requires 2", async () => accepted([marker(1, "one", "the first", [2]), two]));

console.log("-- a dry run to 2 on an empty database");
console.log(`plan: ${planText(2)}; tables afterwards: ${db.list().length}`);

console.log("-- migrate to 2");
await attempt("log", () => migrate(2));
printState();
await db.insert("users", ["Ann@Example.org", "Ann"]);
await db.insert("users", ["bob@example.org", "Bob"]);
await db.insert("users", ["ann@example.org", "Ann B."]);
await db.insert("orders", ["Ann@Example.org", 1250]);
await db.insert("orders", ["bob@example.org", 0]);
await db.insert("orders", ["ann@example.org", 10005]);

console.log("-- the lock");
runner.lock("deploy-41");
await attempt("migrate to 6", () => migrate(6));
console.log(`a dry run needs no lock: ${planText(6)}`);
runner.unlock();

console.log("-- migrate to 6 while two users differ only by case");
const before = [...schema(), ...rowTexts("users"), ...rowTexts("orders")].join("\n");
try {
  await runner.migrate(6);
} catch (error) {
  if (!(error instanceof MigrationFailed)) throw error;
  for (const line of error.log) {
    console.log("  " + line);
  }
  console.log(`${error.name}: ${error.message}`);
  console.log(`failed at ${error.version} with a ${error.reason.name}; undone: ${error.undone.join(" ")}`);
}
printState();
const after = [...schema(), ...rowTexts("users"), ...rowTexts("orders")].join("\n");
console.log(`tables and rows as before the run: ${after === before}`);

console.log("-- rename one user, migrate to 5");
const renamed = await db.update("users", "email", (row) =>
  row.get("name") === "Ann B." ? "ann.b@example.org" : (row.get("email") ?? ""),
);
console.log(`users changed: ${renamed}`);
await attempt("log", () => migrate(5));

console.log("-- roll back to 3");
await attempt("log", () => migrate(3));
printState();

console.log("-- migrate to 6");
await attempt("log", () => migrate(6));
printState();
for (const line of [...rowTexts("users"), ...rowTexts("orders")]) {
  console.log("  " + line);
}

console.log("-- what the history refuses");
await attempt("roll back to 5", () => migrate(5));
await attempt("migrate to 9", () => migrate(9));
const reworded = catalog().map((migration) =>
  migration.version === 3 ? marker(3, migration.name, "add orders.status, open for every order") : migration,
);
await attempt("description of 3 edited", async () => `at version ${new Runner(db, reworded).current()}`);
const shorter = catalog().filter((migration) => migration.version <= 4);
await attempt("catalog cut after 4", async () => `at version ${new Runner(db, shorter).current()}`);
await attempt("the catalog as applied", async () => `at version ${new Runner(db, catalog()).current()}`);
