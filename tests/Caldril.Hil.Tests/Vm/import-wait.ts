import { first } from "./waiting.ts";
import { second } from "./sibling.ts";

console.log(first, second);
// > start
// > sibling
// > resume
// > 1 2
