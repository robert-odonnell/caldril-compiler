// node generate.mjs <set> <programs.json>: writes a set of programs, each with what it emits on Node.
import { writeFileSync } from "node:fs";
import { broad, targeted, rewrites } from "./spreads.mjs";
import { closures, closureForms } from "./closures.mjs";
import { scripts } from "./programs.mjs";
import { shapes } from "./shapes.mjs";
import { joins, joinsNext } from "./joins.mjs";
import { made } from "./made.mjs";
import { everyday } from "./everyday.mjs";

const sets = {
  "spreads": () => [...broad(), ...targeted(), ...rewrites()], "spreads-broad": broad, "spreads-targeted": targeted, "spreads-rewrites": rewrites,
  "closures": () => [...closures(), ...closureForms()], "closure-forms": closureForms,
  "shapes": shapes,
  "joins": joins, "joins-next": joinsNext, "made": made, "everyday": everyday,
  // SEED=n gives other programs, COUNT=n that many of each piece.
  "programs": () => scripts(Number(process.env.COUNT ?? 60), Number(process.env.SEED ?? 1)),
};
const [name, file] = process.argv.slice(2);
if (!(name in sets) || !file) { console.error(`node generate.mjs <${Object.keys(sets).join(" | ")}> <programs.json>`); process.exit(2); }
const list = await sets[name]();
writeFileSync(file, JSON.stringify(list));
console.log(`${name}: ${list.length} programs`);
