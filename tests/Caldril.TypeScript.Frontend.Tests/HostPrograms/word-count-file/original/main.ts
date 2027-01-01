import fs from "node:fs";

const text = fs.readFileSync("fixtures/words.txt", "utf8");
const words = text.trim().split(/\s+/).filter(word => word.length > 0);
console.log(words.length);
