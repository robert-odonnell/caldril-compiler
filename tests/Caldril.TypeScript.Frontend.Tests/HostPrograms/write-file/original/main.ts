import { readFileSync, writeFileSync } from "node:fs";

writeFileSync("report.txt", "items=3\n", "utf8");
process.stdout.write(readFileSync("report.txt", "utf8"));
