import { readdirSync } from "node:fs";

for (const name of readdirSync("fixtures").sort()) {
    console.log(name);
}
