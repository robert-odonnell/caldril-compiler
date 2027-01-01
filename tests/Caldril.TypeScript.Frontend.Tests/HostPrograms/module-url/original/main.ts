import { readFileSync } from "node:fs";

const path = new URL("../fixtures/greeting.txt", import.meta.url);
console.log(readFileSync(path, "utf8").trim());
