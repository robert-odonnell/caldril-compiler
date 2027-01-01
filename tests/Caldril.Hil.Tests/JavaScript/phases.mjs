import defer * as later from "./given.mjs";
import source code from "./part.js";
import item from "./list.json" with { type: "json" };
export { later };
export const read = () => [later.given, code, item];
export const load = name => [import.defer(name), import.source(name)];
