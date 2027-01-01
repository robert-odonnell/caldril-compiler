import { parse } from "./parser.ts";
import { compact } from "./printer.ts";
import { equal, type Json, type Field } from "./value.ts";
// Merge patches replace arrays as a unit. Within objects, a null patch member removes its key.
function merge(old: Json, patch: Json): Json {
  if (patch.kind !== "object") return patch;
  const fields: Field[] = old.kind === "object" ? old.fields.slice() : [];
  for (const field of patch.fields) {
    const at = fields.findIndex((f) => f.key === field.key);
    if (field.value.kind === "null") {
      if (at >= 0) fields.splice(at, 1);
      continue;
    }
    const prior = at < 0 ? ({ kind: "null" } as const) : fields[at].value;
    const next = { key: field.key, value: merge(prior, field.value) };
    if (at < 0) fields.push(next);
    else fields[at] = next;
  }
  return { kind: "object", fields };
}

class Revisions {
  private states: Json[];
  constructor(initial: string) {
    this.states = [parse(initial)];
  }
  apply(text: string): void {
    const current = this.states[this.states.length - 1];
    const patch = parse(text);
    const next = merge(current, patch);
    if (!equal(next, merge(next, patch)))
      throw new Error("patch must be idempotent");
    console.log("patch " + compact(patch));
    if (equal(current, next)) {
      console.log("unchanged");
      return;
    }
    this.states.push(next);
    this.report();
  }
  undo(): void {
    if (this.states.length > 1) this.states.pop();
    this.report();
  }
  report(): void {
    console.log(
      `v${this.states.length - 1} ${compact(this.states[this.states.length - 1])}`,
    );
  }
}

const prefs = new Revisions(
  '{"theme":"linen","alerts":{"sound":true,"hour":8},"pins":["home"]}',
);

prefs.report();

for (const patch of [
  '{"alerts":{"hour":9,"weekdays":true}}',
  '{"theme":null,"pins":["café","port"]}',
  '{"theme":null}',
  '{"alerts":{"sound":null}}',
  '{"alerts":false}',
  '{"alerts":{"hour":10}}',
  "null",
  '{"restored":true}',
])
  prefs.apply(patch);

prefs.undo();
prefs.undo();
